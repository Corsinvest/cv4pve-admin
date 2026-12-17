/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Common;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Vm;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Vm;

public partial class Charts(IAdminService adminService) : IRefreshableData, IClusterName, IDisposable
{
    [EditorRequired, Parameter] public IClusterResourceVm Vm { get; set; } = default!;
    [EditorRequired, Parameter] public string ClusterName { get; set; } = default!;

    private RrdDataTimeFrame RrdDataTimeFrame { get; set; } = RrdDataTimeFrame.Day;
    private RrdDataConsolidation RrdDataConsolidation { get; set; } = RrdDataConsolidation.Average;
    private IEnumerable<VmRrdData> Items { get; set; } = [];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _disposed;
    private DateTime _lastLoad;

    private string SyncGroup { get; } = Guid.NewGuid().ToString("N");
    private double ViewStart { get; set; }
    private double ViewEnd { get; set; } = 1;

    // The pressure (PSI) is collected from Proxmox VE 9
    private bool ShowPressure { get; set; }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            ShowPressure = await PveAdminHelper.GetNodeMajorVersionAsync(await adminService[ClusterName].GetPveClientAsync(), Vm.Node) >= 9;
        }
        catch
        {
            ShowPressure = false;
        }

        await LoadAsync();
    }

    private void ResetZoom()
    {
        ViewStart = 0;
        ViewEnd = 1;
    }

    private Task TimeFrameChangedAsync()
    {
        ResetZoom();
        return LoadAsync();
    }

    // The RRD data of Proxmox VE changes once a minute
    public Task RefreshDataAsync() => DateTime.UtcNow - _lastLoad < TimeSpan.FromSeconds(30) ? Task.CompletedTask : LoadAsync();

    private async Task LoadAsync()
    {
        if (_disposed || !await _refreshLock.WaitAsync(0)) { return; }

        try
        {
            Items = await adminService[ClusterName].CachedData.GetRrdDataAsync(Vm.Node,
                                                                               Vm.VmType,
                                                                               Vm.VmId,
                                                                               RrdDataTimeFrame,
                                                                               RrdDataConsolidation,
                                                                               false);
            _lastLoad = DateTime.UtcNow;
            await InvokeAsync(StateHasChanged);
        }
        finally
        {
            if (!_disposed) { _refreshLock.Release(); }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _refreshLock.Dispose();
    }
}
