/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components;

public partial class Nodes : IClusterName
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;
    [SupplyParameterFromQuery] public string? Node { get; set; }

    private ResourcesView? ResourcesExRef { get; set; }
    private DataGridSettings DataGridSettings { get; set; } = new();

    private bool _expanded;
    private bool _expandPending;
    private string? _lastNode;

    protected override void OnParametersSet()
    {
        if (Node == _lastNode) { return; }
        _lastNode = Node;
        _expanded = false;
        _expandPending = ResourcesExRef != null && !string.IsNullOrEmpty(Node);
    }

    private void OnDataLoaded()
    {
        if (_expanded || string.IsNullOrEmpty(Node)) { return; }
        _expandPending = true;
        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_expandPending || ResourcesExRef == null) { return; }
        _expandPending = false;
        _expanded = true;
        await ResourcesExRef.ExpandRowsAsync(ResourcesExRef.GetItems().Where(a => a.Node == Node));
    }

    protected override void OnInitialized()
        => RadzenHelper.MakeDataGridSettings(DataGridSettings,
                                             [nameof(ClusterResourceItem.Status),
                                              nameof(ClusterResourceItem.Description),
                                              nameof(ClusterResourceItem.CpuUsagePercentage),
                                              nameof(ClusterResourceItem.MemoryUsagePercentage),
                                              nameof(ClusterResourceItem.DiskUsagePercentage),
                                              nameof(ClusterResourceItem.HealthScore),
                                              nameof(ClusterResourceItem.Uptime)]);
}
