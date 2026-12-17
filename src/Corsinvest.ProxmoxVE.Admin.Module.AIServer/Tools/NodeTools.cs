/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Text.Json;
using Corsinvest.ProxmoxVE.Admin.Module.AIServer.Helpers;
using Corsinvest.ProxmoxVE.Admin.Module.AIServer.Services;
using Corsinvest.ProxmoxVE.Api.Extension;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Common;
using Corsinvest.ProxmoxVE.Api.Shared.Utils;

namespace Corsinvest.ProxmoxVE.Admin.Module.AIServer.Tools;

[McpServerToolType]
internal static class NodeTools
{
    [McpServerTool(ReadOnly = true), Description("List cluster nodes with status and CPU, memory and disk usage. The Full detail level adds uptime, totals and the network traffic counters")]
    public static async Task<string> ListNodes([Description("Cluster name")] string cluster_name,
                                               IAiServerService aiServerService,
                                               [Description("Detail level: Minimal (default) or Full (optional)")] VmTools.DetailLevel detail_level = VmTools.DetailLevel.Minimal)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListNodes))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var nodes = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Node
                                       && a.Status != PveConstants.StatusUnknown)
                           .ToList();

        nodes = [.. await aiServerService.HasAsync(cluster_name, nodes)];

        return detail_level == VmTools.DetailLevel.Full
            ? aiServerService.SerializeTable(nodes.OrderBy(a => a.Node)
                                                  .Select(a => new
                                                  {
                                                      node = a.Node,
                                                      status = a.Status,
                                                      uptime = a.Uptime,
                                                      cpu_usage = a.CpuUsagePercentage,
                                                      cpu_total = a.CpuSize,
                                                      memory_usage = a.MemoryUsage,
                                                      memory_total = a.MemorySize,
                                                      memory_usage_percentage = a.MemoryUsagePercentage,
                                                      disk_usage = a.DiskUsage,
                                                      disk_total = a.DiskSize,
                                                      disk_usage_percentage = a.DiskUsagePercentage,
                                                      level = a.NodeLevel,
                                                      network_in = a.NetIn,
                                                      network_out = a.NetOut
                                                  }))
            : aiServerService.SerializeTable(nodes.OrderBy(a => a.Node)
                                                  .Select(a => new
                                                  {
                                                      node = a.Node,
                                                      status = a.Status,
                                                      cpu_usage = a.CpuUsagePercentage,
                                                      memory_usage_percentage = a.MemoryUsagePercentage,
                                                      disk_usage_percentage = a.DiskUsagePercentage
                                                  }));
    }

    [McpServerTool(ReadOnly = true), Description("Get detailed status of a single cluster node (CPU model, kernel version, PVE version, memory, swap, load average, root fs)")]
    public static async Task<string> GetNodeStatus([Description("Cluster name")] string cluster_name,
                                                   [Description("Node name")] string node,
                                                   IAiServerService aiServerService)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.GetNodeStatus))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var nodeResource = (await clusterClient.CachedData.GetResourcesAsync(false))
                               .FirstOrDefault(a => a.ResourceType == ClusterResourceType.Node
                                                    && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase));

        if (nodeResource == null) { return JsonSerializer.Serialize(new { error = $"Node '{node}' not found" }); }

        if (!(await aiServerService.HasAsync(cluster_name, [nodeResource])).Any())
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var pveClient = await clusterClient.GetPveClientAsync();
        var status = await pveClient.Nodes[node].Status.GetAsync();

        if (status == null) { return JsonSerializer.Serialize(new { error = $"Node '{node}' not found or unreachable" }); }

        var loadAvg = status.LoadAvg.ToArray();
        return JsonSerializer.Serialize(new
        {
            node,
            pve_version = status.PveVersion,
            kernel_version = status.CurrentKernel?.Release,
            kernel_sysname = status.CurrentKernel?.Sysname,
            uptime = status.Uptime,
            cpu_usage = status.Cpu,
            load_avg_1m = loadAvg.Length > 0 ? loadAvg[0] : null,
            load_avg_5m = loadAvg.Length > 1 ? loadAvg[1] : null,
            load_avg_15m = loadAvg.Length > 2 ? loadAvg[2] : null,
            cpu_model = status.CpuInfo?.Model,
            cpu_sockets = status.CpuInfo?.Sockets,
            cpu_cores = status.CpuInfo?.Cores,
            cpu_mhz = status.CpuInfo?.Mhz,
            memory_used = status.Memory?.Used,
            memory_total = status.Memory?.Total,
            memory_free = status.Memory?.Free,
            swap_used = status.Swap?.Used,
            swap_total = status.Swap?.Total,
            rootfs_used = status.RootFs?.Used,
            rootfs_total = status.RootFs?.Total,
            rootfs_avail = status.RootFs?.Available,
            boot_mode = status.BootInfo?.Mode,
            secure_boot = status.BootInfo?.Secureboot,
            io_delay = status.Wait
        });
    }

    [McpServerTool(ReadOnly = true), Description("List cluster replications with status and schedule")]
    public static async Task<string> ListReplications([Description("Cluster name")] string cluster_name,
                                                      IAiServerService aiServerService)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListReplications))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var nodes = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Node)
                           .ToList();

        nodes = [.. await aiServerService.HasAsync(cluster_name, nodes)];

        var vmIds = await VisibleVmIdsAsync(aiServerService, clusterClient, cluster_name);
        var allReplications = await Task.WhenAll(nodes.Select(node => clusterClient.CachedData.GetReplicationsAsync(node.Node, null, false).AsTask()));

        return aiServerService.SerializeTable(allReplications.SelectMany(a => a)
                                                             .Where(a => vmIds.Contains(a.Guest + string.Empty))
                                                             .Select(a => new
                                                             {
                                                                 id = a.Id,
                                                                 vmid = a.Guest,
                                                                 source = a.Source,
                                                                 target = a.Target,
                                                                 type = a.Type,
                                                                 disabled = a.Disable,
                                                                 schedule = a.Schedule,
                                                                 last_sync = a.LastSync,
                                                                 next_sync = a.NextSync,
                                                                 duration = a.Duration,
                                                                 fail_count = a.FailCount,
                                                                 error = a.Error
                                                             })
                                                             .OrderBy(a => a.id));
    }

    [McpServerTool(ReadOnly = true), Description("Get historical metrics data (CPU, Memory, Network, etc.) for cluster nodes")]
    public static async Task<string> ListNodeRrdData([Description("Cluster name")] string cluster_name,
                                                     [Description("Time frame: Hour, Day, Week, Month, Year")] RrdDataTimeFrame time_frame,
                                                     [Description("Consolidation method: Average, Maximum")] RrdDataConsolidation consolidation,
                                                     [Description("Metric categories: Cpu (LoadAvg,iowait), Memory (Swap), Disk, Network, Pressure (PSI, PVE 9.0+), All")] VmTools.RrdMetricCategory metrics,
                                                     IAiServerService aiServerService,
                                                     [Description("Array of node names to get RRD data for (optional, all nodes if empty)")] string[]? nodes = null)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListNodeRrdData))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var allNodes = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Node
                                       && a.Status != PveConstants.StatusUnknown)
                           .ToList();

        allNodes = [.. await aiServerService.HasAsync(cluster_name, allNodes)];

        var targetNodes = nodes?.Length > 0
            ? [.. allNodes.Where(n => nodes.Contains(n.Node, StringComparer.OrdinalIgnoreCase))]
            : allNodes;

        var results = new List<object>();

        foreach (var node in targetNodes)
        {
            var rrdData = await clusterClient.CachedData.GetRrdDataAsync(node.Node, time_frame, consolidation, false);

            results.Add(new
            {
                node = node.Node,
                data = rrdData.Select(d =>
                {
                    var obj = new Dictionary<string, object> { { "time", d.TimeDate } };

                    if (metrics.HasFlag(VmTools.RrdMetricCategory.Cpu))
                    {
                        obj["cpu_usage"] = d.CpuUsagePercentage;
                        obj["cpu_total"] = d.CpuSize;
                        obj["loadavg"] = d.Loadavg;
                        obj["iowait"] = d.IoWait;
                    }

                    if (metrics.HasFlag(VmTools.RrdMetricCategory.Memory))
                    {
                        obj["memory_usage"] = d.MemoryUsage;
                        obj["memory_total"] = d.MemorySize;
                        obj["swap_usage"] = d.SwapUsage;
                        obj["swap_total"] = d.SwapSize;
                    }

                    if (metrics.HasFlag(VmTools.RrdMetricCategory.Disk))
                    {
                        obj["root_usage"] = d.RootUsage;
                        obj["root_total"] = d.RootSize;
                    }

                    if (metrics.HasFlag(VmTools.RrdMetricCategory.Network))
                    {
                        obj["network_in"] = d.NetIn;
                        obj["network_out"] = d.NetOut;
                    }

                    if (metrics.HasFlag(VmTools.RrdMetricCategory.Pressure))
                    {
                        obj["pressure_cpu_some"] = d.PressureCpuSome;
                        obj["pressure_io_some"] = d.PressureIoSome;
                        obj["pressure_io_full"] = d.PressureIoFull;
                        obj["pressure_memory_some"] = d.PressureMemorySome;
                        obj["pressure_memory_full"] = d.PressureMemoryFull;
                    }

                    return obj;
                }).ToArray()
            });
        }

        return JsonSerializer.Serialize(new { nodes = results });
    }

    [McpServerTool(ReadOnly = true), Description("List cluster tasks (active and recent)")]
    public static async Task<string> ListTasks([Description("Cluster name")] string cluster_name,
                                               IAiServerService aiServerService,
                                               [Description("Status filter: running, stopped (optional, all if omitted)")] string? status = null,
                                               [Description("Task type filter: vzdump, qmstart, qmstop, etc. (optional)")] string? type = null,
                                               [Description("Maximum number of tasks to return (default: 50)")] int limit = 50)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListTasks))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        if (limit <= 0) { limit = 50; }
        var client = await clusterClient.GetPveClientAsync();

        var nodes = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Node
                                       && a.Status != PveConstants.StatusUnknown)
                           .ToList();

        nodes = [.. await aiServerService.HasAsync(cluster_name, nodes)];

        var vmIds = await VisibleVmIdsAsync(aiServerService, clusterClient, cluster_name);
        var allTasks = new List<(DateTime StartTime, object Row)>();

        foreach (var node in nodes)
        {
            var tasks = await client.Nodes[node.Node].Tasks.GetAsync(limit: limit, typefilter: type);
            allTasks.AddRange(tasks
                // A task about a guest is shown with the guest. The others, as updates or services, are of the node.
                .Where(t => !long.TryParse(t.VmId, out _) || vmIds.Contains(t.VmId))
                .Where(t => string.IsNullOrEmpty(status) || t.Status.Equals(status, StringComparison.OrdinalIgnoreCase))
                .Select(t => (t.StartTimeDate, (object)new
                {
                    upid = t.UniqueTaskId,
                    node = t.Node,
                    type = t.Type,
                    description = t.Description,
                    status = t.Status,
                    user = t.User,
                    start_time = t.StartTimeDate,
                    end_time = t.EndTime > 0 ? t.EndTimeDate : (DateTime?)null,
                    duration = t.DurationInfo
                })));
        }

        return aiServerService.SerializeTable(allTasks.OrderByDescending(t => t.StartTime).Take(limit).Select(t => t.Row));
    }

    [McpServerTool(ReadOnly = true), Description("Get the status and the log lines of a task, from its UPID (returned by ListTasks and by the tools that start a task)")]
    public static async Task<string> GetTaskLog([Description("Cluster name")] string cluster_name,
                                                [Description("Task UPID")] string upid,
                                                IAiServerService aiServerService,
                                                [Description("Maximum number of log lines (optional, default 200)")] int limit = 200)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.GetTaskLog))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        // UPID:node:pid:pstart:starttime:type:id:user:
        var parts = upid.Split(':');
        if (parts.Length < 8 || parts[0] != "UPID") { return JsonSerializer.Serialize(new { error = $"Invalid UPID '{upid}'" }); }
        var (node, id) = (parts[1], parts[6]);

        if (await VisibleNodeAsync(aiServerService, clusterClient, cluster_name, node) is { } nodeError) { return nodeError; }
        if (long.TryParse(id, out _) && !(await VisibleVmIdsAsync(aiServerService, clusterClient, cluster_name)).Contains(id))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        if (limit <= 0) { limit = 200; }
        var client = await clusterClient.GetPveClientAsync();
        var status = await client.Nodes[node].Tasks[upid].Status.GetAsync();
        var lines = await client.Nodes[node].Tasks[upid].Log.GetAsync(limit: limit);

        return JsonSerializer.Serialize(new
        {
            upid,
            node,
            type = status.Type,
            user = status.User,
            status = status.Status,
            exit_status = status.ExitStatus,
            log = lines
        });
    }

    [McpServerTool(ReadOnly = true), Description("Read the system log (journal) of a node, the most recent lines last")]
    public static async Task<string> GetNodeSyslog([Description("Cluster name")] string cluster_name,
                                                   [Description("Node name")] string node,
                                                   IAiServerService aiServerService,
                                                   [Description("Maximum number of lines (optional, default 100)")] int limit = 100,
                                                   [Description("Only lines since this time, e.g. '2026-12-17 08:00:00' (optional)")] string? since = null,
                                                   [Description("Only lines until this time, e.g. '2026-12-17 09:00:00' (optional)")] string? until = null,
                                                   [Description("Only lines of this service, e.g. pveproxy, pvedaemon, corosync (optional)")] string? service = null)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.GetNodeSyslog))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        if (await VisibleNodeAsync(aiServerService, clusterClient, cluster_name, node) is { } nodeError) { return nodeError; }

        if (limit <= 0) { limit = 100; }
        var client = await clusterClient.GetPveClientAsync();
        var count = await client.Nodes[node].Syslog.Syslog(limit: 1, service: service, since: since, until: until);
        if (!count.IsSuccessStatusCode) { return JsonSerializer.Serialize(new { error = count.GetError() }); }

        var total = (int)count.Response.total;
        var result = await client.Nodes[node].Syslog.Syslog(limit: limit, service: service, since: since, until: until, start: Math.Max(0, total - limit));
        if (!result.IsSuccessStatusCode) { return JsonSerializer.Serialize(new { error = result.GetError() }); }

        var lines = ((IEnumerable<dynamic>)result.Response.data).Select(a => (string)a.t).ToList();
        return JsonSerializer.Serialize(new { node, lines });
    }

    [McpServerTool(ReadOnly = true), Description("Read the cluster log: the events of the cluster (tasks started and ended, errors) with time, node, user and severity")]
    public static async Task<string> GetClusterLog([Description("Cluster name")] string cluster_name,
                                                   IAiServerService aiServerService,
                                                   [Description("Maximum number of entries (optional, default 50)")] int limit = 50)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.GetClusterLog))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        if (limit <= 0) { limit = 50; }
        var nodes = (await clusterClient.CachedData.GetResourcesAsync(false)).Where(a => a.ResourceType == ClusterResourceType.Node);
        HashSet<string> visibleNodes = [.. (await aiServerService.HasAsync(cluster_name, nodes)).Select(a => a.Node)];

        var client = await clusterClient.GetPveClientAsync();
        var items = (await client.Cluster.Log.GetAsync(limit))
                        .Where(a => visibleNodes.Contains(a.Node))
                        .Select(a => new
                        {
                            time = a.TimeDate,
                            node = a.Node,
                            user = a.User,
                            service = a.Service,
                            severity = a.SeverityEnum.ToString(),
                            message = a.Message
                        });

        return aiServerService.SerializeTable(items);
    }

    private static async Task<string?> VisibleNodeAsync(IAiServerService aiServerService, ClusterClient clusterClient, string clusterName, string node)
    {
        var nodeResource = (await clusterClient.CachedData.GetResourcesAsync(false))
                               .FirstOrDefault(a => a.ResourceType == ClusterResourceType.Node
                                                    && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase));

        if (nodeResource == null) { return JsonSerializer.Serialize(new { error = $"Node '{node}' not found" }); }

        return (await aiServerService.HasAsync(clusterName, [nodeResource])).Any()
                ? null
                : JsonSerializer.Serialize(new { error = "Permission denied" });
    }

    private static async Task<HashSet<string>> VisibleVmIdsAsync(IAiServerService aiServerService, ClusterClient clusterClient, string clusterName)
    {
        var vms = (await clusterClient.CachedData.GetResourcesAsync(false)).Where(a => a.ResourceType == ClusterResourceType.Vm);
        return [.. (await aiServerService.HasAsync(clusterName, vms)).Select(a => a.VmId.ToString())];
    }
}
