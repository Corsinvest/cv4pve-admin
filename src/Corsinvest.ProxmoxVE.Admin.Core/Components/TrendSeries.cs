/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Components;

public static class TrendSeries
{
    public static int MaxLines => 8;

    public static IReadOnlyList<T> Top<T>(IReadOnlyList<T> series, Func<T, double> weight, Func<IEnumerable<T>, T> others)
    {
        if (series.Count <= MaxLines) { return series; }
        var ordered = series.OrderByDescending(weight).ToList();
        return [.. ordered.Take(MaxLines), others(ordered.Skip(MaxLines))];
    }
}
