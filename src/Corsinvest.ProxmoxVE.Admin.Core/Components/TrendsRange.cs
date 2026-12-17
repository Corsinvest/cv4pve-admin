/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Components;

public enum TrendsPeriod
{
    Day,
    Week,
    Month,
    Quarter,
    Custom
}

/// <summary>Point of the navigator of the Trends pages.</summary>
public record TrendsPoint(DateTime Date, double Value);

/// <summary>Period shown by the Trends pages, in UTC.</summary>
public record TrendsRange(DateTime From, DateTime To)
{
    /// <summary>Size of the groups of points: none up to one day, one hour up to a week, one day beyond.</summary>
    public TimeSpan? Bucket => (To - From).TotalDays switch
    {
        <= 1 => null,
        <= 7 => TimeSpan.FromHours(1),
        _ => TimeSpan.FromDays(1)
    };

    public DateTime ToBucket(DateTime date)
        => Bucket is { } bucket
            ? new DateTime(date.Ticks - (date.Ticks % bucket.Ticks), date.Kind)
            : date;

    /// <summary>Label of the time axis: the hour within two days, the date beyond.</summary>
    public string AxisFormat => (To - From).TotalDays <= 2 ? "t" : "d";

    public string FormatAxis(object value) => Convert.ToDateTime(value).ToString(AxisFormat);

    /// <summary>Date of a point, with the hour unless the points are grouped by day.</summary>
    public string FormatDate(object value)
        => Convert.ToDateTime(value).ToString(Bucket == TimeSpan.FromDays(1) ? "d" : "g");

    public static TrendsRange FromPeriod(TrendsPeriod period, DateRange? custom)
    {
        var now = DateTime.UtcNow;
        return period switch
        {
            TrendsPeriod.Day => new(now.AddDays(-1), now),
            TrendsPeriod.Week => new(now.AddDays(-7), now),
            TrendsPeriod.Month => new(now.AddDays(-30), now),
            TrendsPeriod.Quarter => new(now.AddDays(-90), now),
            _ => new(DateTime.SpecifyKind(custom!.Start!.Value.Date, DateTimeKind.Utc),
                     DateTime.SpecifyKind(custom.End!.Value.Date.AddDays(1), DateTimeKind.Utc))
        };
    }
}
