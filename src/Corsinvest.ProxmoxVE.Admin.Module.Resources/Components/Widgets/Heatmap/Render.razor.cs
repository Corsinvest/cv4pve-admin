/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using Corsinvest.ProxmoxVE.Api.Extension;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;

namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components.Widgets.Heatmap;

public partial class Render(IAdminService adminService, NavigationManager navigationManager) : IModuleWidget<Settings>
{
    [Parameter] public Settings Settings { get; set; } = default!;
    [Parameter] public EventCallback<Settings> SettingsChanged { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = default!;
    [Parameter] public bool InEditing { get; set; }

    private const int MaxColumns = 20;
    private const int MinColumns = 10;
    private const double NoData = -1;

    private class Cell
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Intensity { get; set; }
        public string ClusterName { get; set; } = default!;
        public ClusterResource Vm { get; set; } = default!;
    }

    private List<Cell> Cells { get; set; } = [];
    private List<string> RowLabels { get; set; } = [];
    private bool Loaded { get; set; }
    private int Columns { get; set; } = 1;

    protected override Task OnInitializedAsync() => RefreshDataAsync();

    public async Task RefreshDataAsync()
    {
        var items = new List<(string ClusterName, ClusterResource Vm)>();
        foreach (var clusterClient in adminService.GetFrom(ClusterNames))
        {
            var clusterName = clusterClient.Settings.Name;
            var vms = (await clusterClient.CachedData.GetResourcesAsync(false))
                            .Where(a => a.ResourceType == ClusterResourceType.Vm
                                        && !a.IsTemplate
                                        && (Settings.ShowStopped || a.IsRunning));

            items.AddRange((await PermissionService.FilterAsync(clusterName, vms)).Select(a => (clusterName, a)));
        }

        var groups = Settings.GroupBy switch
        {
            HeatmapGroupBy.Node => items.GroupBy(a => (a.ClusterName, Label: a.Vm.Node)),
            HeatmapGroupBy.Cluster => items.GroupBy(a => (a.ClusterName, Label: a.ClusterName)),
            _ => items.GroupBy(_ => (ClusterName: string.Empty, Label: string.Empty))
        };

        // Rows from top to bottom: a group longer than MaxColumns goes on more rows
        var rows = new List<(string Label, List<(string ClusterName, ClusterResource Vm)> Items)>();
        foreach (var group in groups.OrderBy(a => a.Key.ClusterName).ThenBy(a => a.Key.Label))
        {
            var chunks = group.OrderBy(a => a.Vm.VmId).Chunk(MaxColumns).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                rows.Add((i == 0 ? group.Key.Label : string.Empty, [.. chunks[i]]));
            }
        }

        Columns = Math.Max(MinColumns, rows.Count == 0 ? 1 : rows.Max(a => a.Items.Count));
        RowLabels = [.. rows.Select(a => a.Label).Reverse()];
        Cells = [.. rows.SelectMany((row, rowIndex) => row.Items.Select((item, col) => new Cell
        {
            X = col,
            Y = rows.Count - 1 - rowIndex,
            Intensity = GetValue(item.Vm) ?? NoData,
            ClusterName = item.ClusterName,
            Vm = item.Vm
        }))];

        Loaded = true;
        await InvokeAsync(StateHasChanged);
    }

    private double? GetValue(ClusterResource vm)
    {
        if (!vm.IsRunning) { return null; }

        return Settings.Metric switch
        {
            HeatmapMetric.Cpu => Math.Round(vm.CpuUsagePercentage * 100, 1),
            HeatmapMetric.Memory => Math.Round(vm.MemoryUsagePercentage * 100, 1),
            HeatmapMetric.Disk => vm.DiskUsage > 0 && vm.DiskSize > 0 ? Math.Round(vm.DiskUsagePercentage * 100, 1) : null,
            HeatmapMetric.HealthScore => vm.HealthScoreCalculated is { } score ? Math.Round(score) : null,
            _ => null
        };
    }

    private IList<SeriesColorRange> ColorRanges
        => Settings.Metric == HeatmapMetric.HealthScore
            ?
            [
                new() { Min = NoData - 0.5, Max = -0.01, Color = "var(--rz-base-300)" },
                new() { Min = 0, Max = 59.99, Color = Colors.Danger },
                new() { Min = 60, Max = 79.99, Color = Colors.Warning },
                new() { Min = 80, Max = 100, Color = Colors.Success },
            ]
            :
            [
                new() { Min = NoData - 0.5, Max = -0.01, Color = "var(--rz-base-300)" },
                new() { Min = 0, Max = 70, Color = Colors.Success },
                new() { Min = 70.01, Max = 80, Color = Colors.Warning },
                new() { Min = 80.01, Max = 1000, Color = Colors.Danger },
            ];

    // Ticks fall every half row: only the ones on a row center get its label
    private string FormatRow(object value)
    {
        var position = Convert.ToDouble(value);
        var index = (int)Math.Round(position);
        return Math.Abs(position - index) < 0.01 && index >= 0 && index < RowLabels.Count
                ? RowLabels[index]
                : string.Empty;
    }

    private string FormatValue(Cell cell)
        => cell.Intensity < 0
            ? cell.Vm.IsRunning ? L["No data available"] : L[cell.Vm.Status]
            : Settings.Metric == HeatmapMetric.HealthScore ? $"{cell.Intensity:F0}" : $"{cell.Intensity:F1}%";

    private string MetricLabel
        => Settings.Metric switch
        {
            HeatmapMetric.Cpu => "CPU",
            HeatmapMetric.Memory => "RAM",
            HeatmapMetric.Disk => L["Disk"],
            HeatmapMetric.HealthScore => L["Health Score"],
            _ => string.Empty
        };

    private void OnSeriesClick(SeriesClickEventArgs args)
    {
        if (args.Data is Cell cell)
        {
            navigationManager.NavigateTo(UrlHelper.Resources.VmUrl(cell.Vm.VmId, cell.ClusterName));
        }
    }
}
