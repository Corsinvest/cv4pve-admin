/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Api.Shared.Models.Common;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Storage;

public partial class Charts(IAdminService adminService) : IRefreshableData, INode, IClusterName, IDisposable
{
    [EditorRequired, Parameter] public string Node { get; set; } = default!;
    [EditorRequired, Parameter] public string Storage { get; set; } = default!;
    [EditorRequired, Parameter] public string ClusterName { get; set; } = default!;

    private RrdDataTimeFrame RrdDataTimeFrame { get; set; } = RrdDataTimeFrame.Day;
    private RrdDataConsolidation RrdDataConsolidation { get; set; } = RrdDataConsolidation.Average;
    private IEnumerable<NodeStorageRrdData> Items { get; set; } = [];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _disposed;
    private DateTime _lastLoad;

    private double ViewStart { get; set; }
    private double ViewEnd { get; set; } = 1;

    protected override Task OnInitializedAsync() => LoadAsync();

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
            Items = await adminService[ClusterName].CachedData.GetRrdDataAsync(Node, Storage, RrdDataTimeFrame, RrdDataConsolidation, false);
            _lastLoad = DateTime.UtcNow;
        }
        finally
        {
            if (!_disposed) { _refreshLock.Release(); }
        }

        if (!Items.Any()) { return; }
    }

    public void Dispose()
    {
        _disposed = true;
        _refreshLock.Dispose();
    }
}
