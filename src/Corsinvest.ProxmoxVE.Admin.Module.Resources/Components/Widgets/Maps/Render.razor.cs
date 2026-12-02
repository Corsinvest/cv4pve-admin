/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using Microsoft.JSInterop;
using OpenLayers.Blazor;

namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components.Widgets.Maps;

public partial class Render(IAdminService adminService,
                            IJSRuntime jsRuntime,
                            DialogService DialogService) : IModuleWidget<object>, IDisposable
{
    [Parameter] public object Settings { get; set; } = default!;
    [Parameter] public EventCallback<object> SettingsChanged { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = [];
    [Parameter] public bool InEditing { get; set; }

    private OpenStreetMap RefMap { get; set; } = default!;
    private bool Initalized { get; set; }
    private IEnumerable<Data> Items { get; set; } = [];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _disposed;

    private record Data(string ClusterName, Coordinate Coordinate, PinColor PinColor);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await jsRuntime.InvokeVoidAsync("eval",
                                            """
                                                 if (!document.getElementById('openlayers-css')) {
                                                     var link = document.createElement('link');
                                                     link.rel = 'stylesheet';
                                                     link.href = 'lib/openlayers/ol.css';
                                                     link.id = 'openlayers-css';
                                                     document.head.appendChild(link);
                                                 }

                                                 if (!document.getElementById('openlayers-js'))
                                                 {
                                                     var script = document.createElement('script');
                                                     script.src = 'lib/openlayers/dist/ol.min.js';
                                                     script.id = 'openlayers-js';
                                                     document.head.appendChild(script);
                                                 }
                                                 """);

            //await RefreshDataAsync();
            //if (RefMap != null) { await RefMap.CenterToCurrentGeoLocation(); }
        }
    }

    protected override async Task OnInitializedAsync()
    {
        Items = adminService.Select(a => new Data(a.Settings.Name,
                                                  new(a.Settings.Longitude, a.Settings.Latitude),
                                                  PinColor.Blue));

        await RefreshDataAsync();

        Initalized = true;
    }

    private bool _centered;

    // Once, on the clusters that have a position; the browser location only when none has one
    private async Task OnRenderCompleteAsync()
    {
        if (_centered) { return; }
        _centered = true;

        var located = Items.Where(a => a.Coordinate.Latitude != 0 || a.Coordinate.Longitude != 0).ToList();
        if (located.Count == 0)
        {
            await RefMap.CenterToCurrentGeoLocation();
        }
        else if (located.Count == 1)
        {
            await RefMap.SetCenter(located[0].Coordinate);
            await RefMap.SetZoom(8);
        }
        else
        {
            await RefMap.SetZoomToExtent(ExtentType.Markers, [60, 60, 60, 60]);
        }
    }

    private Task OnMarkerClickAsync(string clusterName)
        => DialogService.OpenAsync<ClusterDetailDialog>(L["Cluster {0}", clusterName],
                                                        new() { [nameof(ClusterDetailDialog.ClusterName)] = clusterName },
                                                        new DialogOptions
                                                        {
                                                            Draggable = true,
                                                            Resizable = true
                                                        });

    public async Task RefreshDataAsync()
    {
        if (_disposed || !await _refreshLock.WaitAsync(0)) { return; }
        try
        {
            await RefreshDataAsyncInt();
        }
        finally
        {
            if (!_disposed) { _refreshLock?.Release(); }
        }
    }

    private async Task RefreshDataAsyncInt()
    {
        var items = new List<Data>();

        foreach (var item in Items)
        {
            var dataUsages = await adminService[item.ClusterName].GetResourceUsage(L, false);
            items.Add(new Data(item.ClusterName,
                                    item.Coordinate,
                                    dataUsages.Any(a => a.Usage > 80)
                                    ? PinColor.Red
                                    : PinColor.Green));
        }

        Items = items;
    }

    public void Dispose()
    {
        _disposed = true;
        _refreshLock?.Dispose();
        GC.SuppressFinalize(this);
    }
}
