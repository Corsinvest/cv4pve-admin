/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Common;

public class NodeCardInfo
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

    public void AddPoint(double cpu, double ram)
    {
        if (History.Count >= MaxHistory) { History.Dequeue(); }
        History.Enqueue(new HistoryPoint(_historyIndex++, Math.Round(cpu * 100, 1), Math.Round(ram * 100, 1)));
    }
}
