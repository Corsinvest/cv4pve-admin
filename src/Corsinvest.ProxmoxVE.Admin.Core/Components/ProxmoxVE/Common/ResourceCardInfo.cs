/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Models;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Common;

public class ResourceCardInfo
{
    private const int MaxHistory = 20;

    public record HistoryPoint(int X, double Cpu, double Ram);

    public Queue<HistoryPoint> History { get; } = new();
    private int _historyIndex;

    public int VmRunning { get; set; }
    public int VmTotal { get; set; }
    public int CtRunning { get; set; }
    public int CtTotal { get; set; }
    public string? LoadAverage { get; set; }
    public double? IoDelay { get; set; }
    public string? PveVersion { get; set; }

    public static string GetKey(ClusterResourceItem item)
        => item.ResourceType == ClusterResourceType.Node
            ? $"{item.ClusterName}/node/{item.Node}"
            : $"{item.ClusterName}/vm/{item.VmId}";

    // The first points come from the last hour of RRD data, so the trend shows as soon as the card opens
    public bool Seeded { get; set; }

    public void Seed(IEnumerable<(double Cpu, double Ram)> points)
    {
        foreach (var (cpu, ram) in points.TakeLast(MaxHistory)) { AddPoint(cpu, ram); }
        Seeded = true;
    }

    public void AddPoint(double cpu, double ram)
    {
        if (History.Count >= MaxHistory) { History.Dequeue(); }
        History.Enqueue(new HistoryPoint(_historyIndex++, Math.Round(cpu * 100, 1), Math.Round(ram * 100, 1)));
    }
}
