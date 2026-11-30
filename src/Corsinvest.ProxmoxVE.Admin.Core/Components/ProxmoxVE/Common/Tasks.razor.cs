/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Common;

public partial class Tasks(DialogService dialogService,
                           IAdminService adminService) : IRefreshableData, INode, IVmId, IClusterName, IDisposable
{
    [EditorRequired, Parameter] public string ClusterName { get; set; } = default!;
    [Parameter] public string Node { get; set; } = default!;
    [Parameter] public long VmId { get; set; }
    [Parameter] public string Style { get; set; } = default!;

    private bool IsLoading { get; set; }
    private bool ForNode => !string.IsNullOrEmpty(Node);
    private bool ForVm => VmId > 0;
    private RadzenDataGrid<NodeTask> DataGridRef { get; set; } = default!;
    private IEnumerable<NodeTask> Items { get; set; } = default!;
    private IList<NodeTask> SelectedItems { get; set; } = [];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _disposed;
    private bool _validColumnClick;

    protected override Task OnInitializedAsync() => RefreshDataAsync();

    public async Task RefreshDataAsync()
    {
        if (_disposed || !await _refreshLock.WaitAsync(0)) { return; }

        IsLoading = true;
        SelectedItems.Clear();

        try
        {
            var client = await adminService[ClusterName].GetPveClientAsync();

            Items = ForNode
                        ? await client.Nodes[Node]
                                      .Tasks.GetAsync(limit: 500,
                                                      start: 0,
                                                      vmid: ForVm
                                                            ? Convert.ToInt32(VmId)
                                                            : null)
                        : await client.Cluster.Tasks.GetAsync();
        }
        finally
        {
            IsLoading = false;
            if (!_disposed) { _refreshLock.Release(); }
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task RowSelectAsync(NodeTask item)
    {
        if (_validColumnClick) { await ShowEditorAsync(item); }
    }

    private static BadgeStyle StatusStyle(NodeTask item)
        => string.IsNullOrEmpty(item.Status)
            ? BadgeStyle.Info
            : item.StatusOk
                ? BadgeStyle.Success
                : BadgeStyle.Danger;

    private static void RowRender(RowRenderEventArgs<NodeTask> args)
    {
        if (!args.Data!.StatusOk) { args.SetRowStyleError(); }
    }

    private void CellClick(DataGridCellMouseEventArgs<NodeTask> e) => _validColumnClick = nameof(NodeTask.Status) == e.Column!.Property;

    private async Task ShowEditorAsync(NodeTask item)
    {
        var client = await adminService[ClusterName].GetPveClientAsync();

        await dialogService.OpenSideLogAsync(L["Task viewer: {0}", item.Description],
                                                     (await client.Nodes[item.Node]
                                                                  .Tasks[item.UniqueTaskId]
                                                                  .Log.GetAsync(limit: 10000))
                                                     .JoinAsString(Environment.NewLine));
    }

    public void Dispose()
    {
        _disposed = true;
        _refreshLock.Dispose();
    }
}
