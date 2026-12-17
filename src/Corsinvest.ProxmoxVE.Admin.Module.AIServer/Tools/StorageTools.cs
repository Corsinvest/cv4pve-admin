/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Text.Json;
using Corsinvest.ProxmoxVE.Admin.Core.Commands;
using Corsinvest.ProxmoxVE.Admin.Core.Commands.Storage;
using Corsinvest.ProxmoxVE.Admin.Module.AIServer.Helpers;
using Corsinvest.ProxmoxVE.Admin.Module.AIServer.Services;
using Corsinvest.ProxmoxVE.Api.Extension;
using Corsinvest.ProxmoxVE.Api.Shared.Utils;

namespace Corsinvest.ProxmoxVE.Admin.Module.AIServer.Tools;

[McpServerToolType]
internal static class StorageTools
{
    [McpServerTool(ReadOnly = true), Description("List cluster storage with usage statistics and type")]
    public static async Task<string> ListStorage([Description("Cluster name")] string cluster_name,
                                                 IAiServerService aiServerService,
                                                 [Description("Storage type filter: dir, lvm, lvmthin, zfs, cephfs, etc. (optional)")] string? type = null,
                                                 [Description("Detail level: Minimal (default) or Full (optional)")] VmTools.DetailLevel detail_level = VmTools.DetailLevel.Minimal)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListStorage))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var storages = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Storage
                                       && a.Status != PveConstants.StatusUnknown)
                           .Where(a => a.Type.Equals(type, StringComparison.OrdinalIgnoreCase), !string.IsNullOrEmpty(type) && !string.IsNullOrWhiteSpace(type))
                           .ToList();

        storages = [.. await aiServerService.HasAsync(cluster_name, storages)];

        return detail_level == VmTools.DetailLevel.Full
                ? aiServerService.SerializeTable(storages.OrderBy(a => a.Storage)
                                                        .Select(a => new
                                                        {
                                                            storage = a.Storage,
                                                            node = a.Node,
                                                            type = a.Type,
                                                            plugin_type = a.PluginType,
                                                            status = a.Status,
                                                            content = a.Content,
                                                            shared = a.Shared,
                                                            is_available = a.IsAvailable,
                                                            disk_usage = a.DiskUsage,
                                                            disk_total = a.DiskSize,
                                                            disk_usage_percentage = a.DiskUsagePercentage
                                                        }))
                : aiServerService.SerializeTable(storages.OrderBy(a => a.Storage)
                                                        .Select(a => new
                                                        {
                                                            storage = a.Storage,
                                                            node = a.Node,
                                                            type = a.Type,
                                                            status = a.Status,
                                                            disk_usage_percentage = a.DiskUsagePercentage
                                                        }));
    }

    [McpServerTool(ReadOnly = true), Description("List cluster pools with descriptions")]
    public static async Task<string> ListPools([Description("Cluster name")] string cluster_name,
                                               IAiServerService aiServerService)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListPools))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var pools = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Pool)
                           .ToList();

        pools = [.. await aiServerService.HasAsync(cluster_name, pools)];

        return aiServerService.SerializeTable(pools.OrderBy(a => a.Pool)
                                                   .Select(a => new
                                                   {
                                                       poolid = a.Pool,
                                                       description = a.Description
                                                   }));
    }

    [McpServerTool(ReadOnly = true), Description("List backups available on a node storage")]
    public static async Task<string> ListBackups([Description("Cluster name")] string cluster_name,
                                                 [Description("Node name")] string node,
                                                 [Description("Storage name")] string storage,
                                                 IAiServerService aiServerService,
                                                 [Description("VM ID filter (optional)")] int? vmid = null)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListBackups))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var storageResource = (await clusterClient.CachedData.GetResourcesAsync(false))
                               .FirstOrDefault(a => a.ResourceType == ClusterResourceType.Storage
                                                    && a.Status != PveConstants.StatusUnknown
                                                    && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase)
                                                    && a.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase));

        if (storageResource == null)
        {
            return JsonSerializer.Serialize(new { error = $"Storage '{storage}' not found on node '{node}'" });
        }

        if (!(await aiServerService.HasAsync(cluster_name, [storageResource])).Any())
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var allowedVmIds = await GetAllowedVmIdsAsync(cluster_name, clusterClient, aiServerService);

        var client = await clusterClient.GetPveClientAsync();
        var contents = await client.Nodes[node].Storage[storage].Content.GetAsync("backup", vmid);

        var results = contents.Where(c => allowedVmIds.Contains(c.VmId))
                              .OrderByDescending(c => c.CreationDate)
                              .Select(c => new
                              {
                                  storage = c.Storage,
                                  volid = c.Volume,
                                  vmid = c.VmId,
                                  format = c.Format,
                                  size = c.Size,
                                  size_info = c.SizeInfo,
                                  creation = c.CreationDate,
                                  notes = c.Notes,
                                  encrypted = c.Encrypted,
                                  verified = c.Verified
                              });

        return aiServerService.SerializeTable(results);
    }

    [McpServerTool(ReadOnly = true), Description("List storage content (ISO, templates, images, backups)")]
    public static async Task<string> ListStorageContent([Description("Cluster name")] string cluster_name,
                                                        [Description("Storage name")] string storage,
                                                        [Description("Node name")] string node,
                                                        IAiServerService aiServerService,
                                                        [Description("Content type filter: iso, vztmpl, backup, images (optional)")] string? content_type = null)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListStorageContent))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var allStorages = (await clusterClient.CachedData.GetResourcesAsync(false))
                           .Where(a => a.ResourceType == ClusterResourceType.Storage
                                       && a.Status != PveConstants.StatusUnknown
                                       && a.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase)
                                       && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase))
                           .ToList();

        allStorages = [.. await aiServerService.HasAsync(cluster_name, allStorages)];

        var targetStorage = allStorages.FirstOrDefault();

        if (targetStorage == null)
        {
            return JsonSerializer.Serialize(new { error = $"Storage '{storage}' not found on node '{node}'" });
        }

        var allowedVmIds = await GetAllowedVmIdsAsync(cluster_name, clusterClient, aiServerService);

        var client = await clusterClient.GetPveClientAsync();

        try
        {
            var contents = await client.Nodes[targetStorage.Node].Storage[storage].Content.GetAsync(content_type);
            // Backup are always associated to a VM: enforce VmId check.
            // ISO/vztmpl/images are not VM-specific: VmId == 0 is legitimate.
            var results = contents.Where(c => c.Content == "backup"
                                                    ? allowedVmIds.Contains(c.VmId)
                                                    : c.VmId == 0 || allowedVmIds.Contains(c.VmId))
                                  .OrderBy(c => c.Content).ThenBy(c => c.Volume)
                                  .Select(c => (object)new
                                  {
                                      volid = c.Volume,
                                      content = c.Content,
                                      content_description = c.ContentDescription,
                                      format = c.Format,
                                      size = c.Size,
                                      size_info = c.SizeInfo,
                                      vmid = c.VmId,
                                      creation = c.CreationDate,
                                      name = c.Name
                                  });

            return aiServerService.SerializeTable(results);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [McpServerTool(ReadOnly = true), Description("List backup jobs and their schedule configuration")]
    public static async Task<string> ListBackupJobs([Description("Cluster name")] string cluster_name,
                                                    IAiServerService aiServerService,
                                                    [Description("Filter by VM ID (optional)")] int? vmid = null)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListBackupJobs))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var resources = await aiServerService.HasAsync(cluster_name, await clusterClient.CachedData.GetResourcesAsync(false));
        var visibleVmIds = resources.Where(a => a.ResourceType == ClusterResourceType.Vm).Select(a => (int)a.VmId).ToHashSet();
        var visibleNodes = resources.Where(a => a.ResourceType == ClusterResourceType.Node).Select(a => a.Node).ToHashSet();
        var vm = vmid == null
                    ? null
                    : resources.FirstOrDefault(a => a.ResourceType == ClusterResourceType.Vm && a.VmId == vmid.Value);

        // A job with no list of guests covers its pool, or every guest (of its node, when it has one).
        bool CoversVm(ClusterBackup job, List<int> all)
            => vm != null
                && (all.Count > 0
                        ? all.Contains(vmid!.Value)
                        : !string.IsNullOrEmpty(job.Pool)
                            ? job.Pool == vm.Pool
                            : string.IsNullOrEmpty(job.Node) || job.Node == vm.Node);

        var client = await clusterClient.GetPveClientAsync();
        var results = (await client.Cluster.Backup.GetAsync())
                        .Select(a => new
                        {
                            job = a,
                            all = (a.VmId + string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)
                                        .Select(v => int.TryParse(v.Trim(), out var id) ? (int?)id : null)
                                        .Where(id => id.HasValue).Select(id => id!.Value).ToList()
                        })
                        // A job with its guests is shown for the guests the caller may see, and lists only those.
                        // A job with no list, as one for every guest, is shown to who may see its node, or every node.
                        .Where(a => a.all.Count > 0
                                        ? a.all.Any(visibleVmIds.Contains)
                                        : string.IsNullOrEmpty(a.job.Node)
                                            ? visibleNodes.Count > 0
                                            : visibleNodes.Contains(a.job.Node))
                        .Where(a => vmid == null || CoversVm(a.job, a.all))
                        .Select(a => new
                        {
                            id = a.job.Id,
                            node = a.job.Node,
                            schedule = a.job.Schedule,
                            enabled = a.job.Enabled,
                            vmids = a.all.Where(visibleVmIds.Contains).ToList(),
                            storage = a.job.Storage,
                            compress = a.job.Compress,
                            mode = a.job.Mode
                        })
                        .ToList();

        return JsonSerializer.Serialize(new { backup_jobs = results });
    }

    [McpServerTool(ReadOnly = false, Destructive = true), Description("Delete content from storage (ISO, template, image, backup). Use ListStorageContent to get the volid.")]
    public static Task<string> DeleteStorageContent([Description("Cluster name")] string cluster_name,
                                                    [Description("Node name")] string node,
                                                    [Description("Storage name")] string storage,
                                                    [Description("Volume ID to delete (e.g. local:iso/debian.iso)")] string volid,
                                                    IAiServerService aiServerService,
                                                    ICommandExecutor commandExecutor,
                                                    [Description(ToolHelper.ConfirmDescription)] bool confirm = false)
        => StorageDeleteContent(cluster_name, node, storage, volid, confirm, Permissions.Tools.DeleteStorageContent, aiServerService, commandExecutor);

    [McpServerTool(ReadOnly = false, Destructive = true), Description("Delete a backup from storage. Use ListBackups to get the volid.")]
    public static Task<string> DeleteBackup([Description("Cluster name")] string cluster_name,
                                            [Description("Node name")] string node,
                                            [Description("Storage name")] string storage,
                                            [Description("Volume ID of the backup to delete (e.g. local:backup/vzdump-qemu-100-2024_01_01.vma.zst)")] string volid,
                                            IAiServerService aiServerService,
                                            ICommandExecutor commandExecutor,
                                            [Description(ToolHelper.ConfirmDescription)] bool confirm = false)
        => StorageDeleteContent(cluster_name, node, storage, volid, confirm, Permissions.Tools.DeleteBackup, aiServerService, commandExecutor);

    [McpServerTool(ReadOnly = true), Description("List ISO images available on a node storage")]
    public static async Task<string> ListIsos([Description("Cluster name")] string cluster_name,
                                              [Description("Node name")] string node,
                                              [Description("Storage name")] string storage,
                                              IAiServerService aiServerService)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListIsos))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var storageResource = (await clusterClient.CachedData.GetResourcesAsync(false))
                               .FirstOrDefault(a => a.ResourceType == ClusterResourceType.Storage
                                                    && a.Status != PveConstants.StatusUnknown
                                                    && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase)
                                                    && a.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase));

        if (storageResource == null) { return JsonSerializer.Serialize(new { error = $"Storage '{storage}' not found on node '{node}'" }); }
        if (!(await aiServerService.HasAsync(cluster_name, [storageResource])).Any()) { return JsonSerializer.Serialize(new { error = "Permission denied" }); }

        var client = await clusterClient.GetPveClientAsync();
        var contents = await client.Nodes[node].Storage[storage].Content.GetAsync("iso");

        return aiServerService.SerializeTable(contents.OrderBy(c => c.Volume).Select(c => new
        {
            volid = c.Volume,
            name = c.Name,
            size = c.Size,
            size_info = c.SizeInfo,
            format = c.Format
        }));
    }

    [McpServerTool(ReadOnly = true), Description("List CT templates available on a node storage")]
    public static async Task<string> ListTemplates([Description("Cluster name")] string cluster_name,
                                                   [Description("Node name")] string node,
                                                   [Description("Storage name")] string storage,
                                                   IAiServerService aiServerService)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.ListTemplates))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var storageResource = (await clusterClient.CachedData.GetResourcesAsync(false))
                               .FirstOrDefault(a => a.ResourceType == ClusterResourceType.Storage
                                                    && a.Status != PveConstants.StatusUnknown
                                                    && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase)
                                                    && a.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase));

        if (storageResource == null) { return JsonSerializer.Serialize(new { error = $"Storage '{storage}' not found on node '{node}'" }); }
        if (!(await aiServerService.HasAsync(cluster_name, [storageResource])).Any()) { return JsonSerializer.Serialize(new { error = "Permission denied" }); }

        var client = await clusterClient.GetPveClientAsync();
        var contents = await client.Nodes[node].Storage[storage].Content.GetAsync("vztmpl");

        return aiServerService.SerializeTable(contents.OrderBy(c => c.Volume).Select(c => new
        {
            volid = c.Volume,
            name = c.Name,
            size = c.Size,
            size_info = c.SizeInfo,
            format = c.Format
        }));
    }

    [McpServerTool(ReadOnly = false, Destructive = true), Description("Delete an ISO image from storage. Use ListIsos to get the volid.")]
    public static Task<string> DeleteIso([Description("Cluster name")] string cluster_name,
                                         [Description("Node name")] string node,
                                         [Description("Storage name")] string storage,
                                         [Description("Volume ID of the ISO to delete (e.g. local:iso/debian.iso)")] string volid,
                                         IAiServerService aiServerService,
                                         ICommandExecutor commandExecutor,
                                         [Description(ToolHelper.ConfirmDescription)] bool confirm = false)
        => StorageDeleteContent(cluster_name, node, storage, volid, confirm, Permissions.Tools.DeleteIso, aiServerService, commandExecutor);

    private static async Task<string> StorageDeleteContent(string clusterName,
                                                           string node,
                                                           string storage,
                                                           string volid,
                                                           bool confirm,
                                                           Permission permission,
                                                           IAiServerService aiServerService,
                                                           ICommandExecutor commandExecutor)
    {
        if (!await aiServerService.CanExecuteToolAsync(clusterName, permission))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        if (!confirm) { return ToolHelper.Preview($"Delete '{volid}' from storage '{storage}' on node {node}"); }

        var result = await commandExecutor.ExecuteAsync(new StorageDeleteContentCommand(clusterName, node, storage, volid));

        return result.IsSuccess
                ? JsonSerializer.Serialize(new { success = true, node, storage, volid })
                : JsonSerializer.Serialize(new { error = result.ErrorMessage });
    }

    [McpServerTool(ReadOnly = false, Destructive = false), Description("Download an ISO image to a node storage from a URL")]
    public static async Task<string> DownloadIso([Description("Cluster name")] string cluster_name,
                                                 [Description("Node name")] string node,
                                                 [Description("Storage name")] string storage,
                                                 [Description("URL of the ISO to download")] string url,
                                                 [Description("Filename to save as (e.g. debian-12.iso)")] string filename,
                                                 IAiServerService aiServerService,
                                                 [Description(ToolHelper.ConfirmDescription)] bool confirm = false)
    {
        if (!await aiServerService.CanExecuteToolAsync(cluster_name, Permissions.Tools.DownloadIso))
        {
            return JsonSerializer.Serialize(new { error = "Permission denied" });
        }

        var (clusterClient, errorJson) = aiServerService.GetClusterClient(cluster_name);
        if (clusterClient == null) { return errorJson!; }

        var storageResource = (await clusterClient.CachedData.GetResourcesAsync(false))
                               .FirstOrDefault(a => a.ResourceType == ClusterResourceType.Storage
                                                    && a.Status != PveConstants.StatusUnknown
                                                    && a.Node.Equals(node, StringComparison.OrdinalIgnoreCase)
                                                    && a.Storage.Equals(storage, StringComparison.OrdinalIgnoreCase));

        if (storageResource == null) { return JsonSerializer.Serialize(new { error = $"Storage '{storage}' not found on node '{node}'" }); }
        if (!(await aiServerService.HasAsync(cluster_name, [storageResource])).Any()) { return JsonSerializer.Serialize(new { error = "Permission denied" }); }

        if (!confirm) { return ToolHelper.Preview($"Download '{url}' as '{filename}' to storage '{storage}' on node {node}"); }

        try
        {
            var client = await clusterClient.GetPveClientAsync();
            var result = await client.Nodes[node].Storage[storage].DownloadUrl.DownloadUrl(content: "iso", filename, url);
            return JsonSerializer.Serialize(new { success = true, node, storage, filename, url, upid = result.Response.Data?.ToString() });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    private static async Task<HashSet<long>> GetAllowedVmIdsAsync(string cluster_name,
                                                                  ClusterClient clusterClient,
                                                                  IAiServerService aiServerService)
    {
        var allVms = (await clusterClient.CachedData.GetResourcesAsync(false))
                         .Where(a => a.ResourceType == ClusterResourceType.Vm).ToList();
        return [.. (await aiServerService.HasAsync(cluster_name, allVms)).Select(v => v.VmId)];
    }
}
