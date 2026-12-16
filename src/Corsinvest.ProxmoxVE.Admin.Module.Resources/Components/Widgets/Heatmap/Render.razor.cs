/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using Corsinvest.ProxmoxVE.Api.Extension;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;

namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components.Widgets.Heatmap;

public partial class Render(IAdminService adminService) : IModuleWidget<Settings>
{
    [Parameter] public Settings Settings { get; set; } = default!;
    [Parameter] public EventCallback<Settings> SettingsChanged { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = default!;
    [Parameter] public bool InEditing { get; set; }

    private record Cell(string ClusterName, ClusterResource Vm, double? Value);

    private List<(string Title, List<Cell> Cells)> Groups { get; set; } = [];
    private bool Loaded { get; set; }

    protected override Task OnInitializedAsync() => RefreshDataAsync();

    public async Task RefreshDataAsync()
    {
        var cells = new List<Cell>();
        foreach (var clusterClient in adminService.GetFrom(ClusterNames))
        {
            var clusterName = clusterClient.Settings.Name;
            var vms = (await clusterClient.CachedData.GetResourcesAsync(false))
                            .Where(a => a.ResourceType == ClusterResourceType.Vm
                                        && !a.IsTemplate
                                        && (Settings.ShowStopped || a.IsRunning));

            foreach (var vm in await PermissionService.FilterAsync(clusterName, vms))
            {
                cells.Add(new(clusterName, vm, GetValue(vm)));
            }
        }

        Groups = Settings.GroupBy switch
        {
            HeatmapGroupBy.Node => [.. cells.GroupBy(a => (a.ClusterName, a.Vm.Node))
                                             .OrderBy(a => a.Key.ClusterName).ThenBy(a => a.Key.Node)
                                             .Select(a => (ClusterNames.Count() > 1 ? $"{a.Key.ClusterName} / {a.Key.Node}" : a.Key.Node,
                                                           a.OrderBy(b => b.Vm.VmId).ToList()))],
            HeatmapGroupBy.Cluster => [.. cells.GroupBy(a => a.ClusterName)
                                               .OrderBy(a => a.Key)
                                               .Select(a => (a.Key, a.OrderBy(b => b.Vm.VmId).ToList()))],
            _ => [(string.Empty, [.. cells.OrderBy(a => a.ClusterName).ThenBy(a => a.Vm.VmId)])]
        };

        Loaded = true;
        await InvokeAsync(StateHasChanged);
    }

    private double? GetValue(ClusterResource vm)
    {
        if (Settings.Metric == HeatmapMetric.HealthScore) { return vm.IsRunning ? vm.HealthScoreCalculated : null; }
        if (!vm.IsRunning) { return null; }

        return Settings.Metric switch
        {
            HeatmapMetric.Cpu => vm.CpuUsagePercentage * 100,
            HeatmapMetric.Memory => vm.MemoryUsagePercentage * 100,
            HeatmapMetric.Disk => vm.DiskUsage > 0 && vm.DiskSize > 0 ? vm.DiskUsagePercentage * 100 : null,
            _ => null
        };
    }

    private string GetColor(Cell cell)
        => cell.Value is not { } value
            ? "var(--rz-base-300)"
            : Settings.Metric == HeatmapMetric.HealthScore
                ? PveAdminUIHelper.GetHealthScoreColor(value)
                : PveAdminUIHelper.GetColorRange(value);

    private string GetTooltip(Cell cell)
    {
        var name = string.IsNullOrEmpty(cell.Vm.Name) ? cell.Vm.Description : cell.Vm.Name;
        var value = cell.Value is { } v
                        ? Settings.Metric == HeatmapMetric.HealthScore ? $"{v:F0}" : $"{v:F1}%"
                        : cell.Vm.IsRunning ? L["No data available"].Value : L[cell.Vm.Status].Value;
        return $"{cell.Vm.VmId} {name} ({cell.Vm.Node}) - {MetricLabel}: {value}";
    }

    private string MetricLabel
        => Settings.Metric switch
        {
            HeatmapMetric.Cpu => "CPU",
            HeatmapMetric.Memory => "RAM",
            HeatmapMetric.Disk => L["Disk"],
            HeatmapMetric.HealthScore => L["Health Score"],
            _ => string.Empty
        };
}
