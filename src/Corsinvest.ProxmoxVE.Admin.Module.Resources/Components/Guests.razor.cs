/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components;

public partial class Guests : IClusterName
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;
    [SupplyParameterFromQuery] public int? VmId { get; set; }

    private ResourcesView? ResourcesExRef { get; set; }
    private bool ShowOsInfo { get; set; }
    private DataGridSettings DataGridSettings { get; set; } = new();

    private bool _expanded;
    private bool _expandPending;
    private int? _lastVmId;

    protected override void OnParametersSet()
    {
        if (VmId == _lastVmId) { return; }
        _lastVmId = VmId;
        _expanded = false;
        _expandPending = ResourcesExRef != null && VmId != null;
    }

    private void OnDataLoaded()
    {
        if (_expanded || VmId == null) { return; }
        _expandPending = true;
        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_expandPending || ResourcesExRef == null) { return; }
        _expandPending = false;
        _expanded = true;
        await ResourcesExRef.ExpandRowsAsync(ResourcesExRef.GetItems().Where(a => a.VmId == VmId));
    }

    protected override void OnInitialized()
        => RadzenHelper.MakeDataGridSettings(DataGridSettings,
                                             [nameof(ClusterResourceItem.Status),
                                              nameof(ClusterResourceItem.Type),
                                              nameof(ClusterResourceItem.Node),
                                              nameof(ClusterResourceItem.Description),
                                              nameof(ClusterResourceItem.CpuUsagePercentage),
                                              nameof(ClusterResourceItem.MemoryUsagePercentage),
                                              nameof(ClusterResourceItem.DiskUsagePercentage),
                                              nameof(ClusterResourceItem.HostCpuUsage),
                                              nameof(ClusterResourceItem.HostMemoryUsage),
                                              nameof(ClusterResourceItem.HealthScore),
                                              nameof(ClusterResourceItem.Uptime)]);

    private async Task ShowOsInfoAfter()
    {
        DataGridSettings = RadzenHelper.MakeDataGridSettings([nameof(ClusterResourceItem.Status),
                                                              nameof(ClusterResourceItem.Type),
                                                              nameof(ClusterResourceItem.Node),
                                                              nameof(ClusterResourceItem.Description),
                                                              nameof(ClusterResourceItem.CpuUsagePercentage),
                                                              nameof(ClusterResourceItem.MemoryUsagePercentage),
                                                              nameof(ClusterResourceItem.DiskUsagePercentage),
                                                              nameof(ClusterResourceItem.HostCpuUsage),
                                                              nameof(ClusterResourceItem.HostMemoryUsage),
                                                              nameof(ClusterResourceItem.Uptime),
                                                              nameof(ClusterResourceItem.OsIcon),
                                                              nameof(ClusterResourceItem.HostName),
                                                              nameof(ClusterResourceItem.OsVersion),
                                                              nameof(ClusterResourceItem.OsType)]);

        await ResourcesExRef!.ReloadSettingsAsync();
        await ResourcesExRef!.RefreshDataAsync();
    }
}
