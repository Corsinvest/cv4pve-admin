/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Components;

/// <summary>
/// Layout of the Trends pages: period, filters, key numbers, one navigator and a grid of charts
/// that zoom together.
/// </summary>
public partial class TrendsView
{
    [Parameter] public TrendsPeriod DefaultPeriod { get; set; } = TrendsPeriod.Week;
    [Parameter] public RenderFragment? Filters { get; set; }
    [Parameter] public RenderFragment? Kpis { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public bool HasData { get; set; }
    [Parameter] public bool Loading { get; set; }
    [Parameter] public EventCallback<TrendsRange> RangeChanged { get; set; }

    /// <summary>Line drawn in the navigator, usually the number of items over time.</summary>
    [Parameter] public IEnumerable<TrendsPoint> NavigatorData { get; set; } = [];

    public TrendsRange Range { get; private set; } = TrendsRange.FromPeriod(TrendsPeriod.Week, null);
    public string SyncGroup { get; } = Guid.NewGuid().ToString("N");
    public double ViewStart { get; set; }
    public double ViewEnd { get; set; } = 1;

    // Every group of the period is drawn, with zero where there is no data,
    // so the navigator stays aligned with the time axis of the charts
    private IEnumerable<TrendsPoint> NavigatorPoints
    {
        get
        {
            if (Range.Bucket is not { } bucket) { return [new(Range.From, 0), .. NavigatorData, new(Range.To, 0)]; }

            var values = NavigatorData.GroupBy(a => a.Date).ToDictionary(a => a.Key, a => a.Sum(b => b.Value));
            var points = new List<TrendsPoint>();
            for (var date = Range.ToBucket(Range.From); date <= Range.To; date += bucket)
            {
                points.Add(new(date, values.GetValueOrDefault(date)));
            }
            return points;
        }
    }

    private TrendsPeriod Period { get; set; }
    private DateRange? CustomRange { get; set; }

    protected override async Task OnInitializedAsync()
    {
        Period = DefaultPeriod;
        Range = TrendsRange.FromPeriod(Period, null);
        await RangeChanged.InvokeAsync(Range);
    }

    public void SetViewStart(double value)
    {
        ViewStart = value;
        StateHasChanged();
    }

    public void SetViewEnd(double value)
    {
        ViewEnd = value;
        StateHasChanged();
    }

    private void ResetZoom()
    {
        ViewStart = 0;
        ViewEnd = 1;
    }

    private async Task OnPeriodChangedAsync(TrendsPeriod period)
    {
        Period = period;
        if (period != TrendsPeriod.Custom) { await ChangeRangeAsync(TrendsRange.FromPeriod(period, null)); }
    }

    private async Task OnCustomRangeChangedAsync()
    {
        // A range is picked with two clicks: wait for the end date
        if (CustomRange?.Start == null || CustomRange.End == null) { return; }
        await ChangeRangeAsync(TrendsRange.FromPeriod(TrendsPeriod.Custom, CustomRange));
    }

    private async Task ChangeRangeAsync(TrendsRange range)
    {
        Range = range;
        ResetZoom();
        await RangeChanged.InvokeAsync(Range);
    }
}
