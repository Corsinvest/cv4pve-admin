/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Commands;
using Corsinvest.ProxmoxVE.Admin.Core.Commands.Node;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;
using Mapster;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Nodes;

public partial class Replication(IAdminService adminService,
                                 DialogService dialogService,
                                 IUiCommandExecutor uiExecutor) : IRefreshableData, INode, IClusterName, IDisposable
{
    [EditorRequired, Parameter] public string ClusterName { get; set; } = default!;
    [Parameter] public string Node { get; set; } = default!;
    [Parameter] public string Style { get; set; } = default!;
    [Parameter] public long? VmId { get; set; } = default!;

    private bool CanScheduleNow { get; set; }
    private bool IsLoading { get; set; }
    private IEnumerable<Data> Items { get; set; } = default!;
    private IList<Data> SelectedItems { get; set; } = [];
    private Data SelectedItem => SelectedItems[0];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _disposed;

    private class Data : NodeReplication, INode
    {
        public string Node { get; set; } = default!;
    }

    protected override async Task OnInitializedAsync()
    {
        CanScheduleNow = VmId.HasValue
                            ? await PermissionService.HasVmAsync(ClusterName, ClusterPermissions.Vm.ReplicationScheduleNow, VmId.Value)
                            : await PermissionService.HasNodeAsync(ClusterName, ClusterPermissions.Node.ReplicationScheduleNow, Node);

        await RefreshDataAsync();
    }

    public async Task RefreshDataAsync()
    {
        if (_disposed || !await _refreshLock.WaitAsync(0)) { return; }

        IsLoading = true;

        try
        {
            var clusterClient = adminService[ClusterName];
            async Task<IEnumerable<Data>> GetData(string node)
            {
                var data = (await clusterClient.CachedData.GetReplicationsAsync(node, VmId, false))
                               .AsQueryable()
                               .ProjectToType<Data>()
                               .ToList();

                data.ForEach(a => a.Node = node);

                return data;
            }

            if (string.IsNullOrEmpty(Node))
            {
                var nodes = (await clusterClient.CachedData.GetResourcesAsync(false))
                                .Where(a => a.ResourceType == ClusterResourceType.Node && a.IsOnline);

                Items = [.. await ParallelHelper.RunManyAsync(nodes, n => GetData(n.Node))];
            }
            else
            {
                Items = await GetData(Node);
            }

            Items = await PermissionService.FilterByVmAsync(ClusterName, Items, a => PermissionExtensions.ParseVmId(a.Guest));
        }
        finally
        {
            IsLoading = false;
            if (!_disposed) { _refreshLock.Release(); }
        }
    }

    private static void RowRender(RowRenderEventArgs<Data> args)
    {
        if (!string.IsNullOrEmpty(args.Data!.Error) || args.Data.FailCount > 0) { args.SetRowStyleError(); }
    }

    private async Task LogAsync()
    {
        var client = await adminService[ClusterName].GetPveClientAsync();
        await dialogService.OpenSideLogAsync(L["Log"],
                                             (await client.Nodes[SelectedItem.Node].Replication[SelectedItem.Id].Log.GetAsync())
                                                .JoinAsString(Environment.NewLine));
    }

    private async Task ScheduleNowAsync()
    {
        if (!CanScheduleNow) { return; }

        await uiExecutor.ExecuteAndNotifyAsync(new ReplicationScheduleNowCommand(ClusterName, SelectedItem.Node, SelectedItem.Id, VmId));
    }

    public void Dispose()
    {
        _disposed = true;
        _refreshLock.Dispose();
    }
}
