/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components.Widgets.Heatmap;

public enum HeatmapMetric
{
    Cpu,
    Memory,
    Disk,
    HealthScore
}

public enum HeatmapGroupBy
{
    None,
    Node,
    Cluster
}

public class Settings
{
    public HeatmapMetric Metric { get; set; } = HeatmapMetric.Cpu;
    public HeatmapGroupBy GroupBy { get; set; } = HeatmapGroupBy.Node;
    public bool ShowStopped { get; set; } = true;
}
