/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components;
using Humanizer;

namespace Corsinvest.ProxmoxVE.Admin.Module.ReplicationAnalytics.Components;

public partial class Trends(IDbContextFactory<ModuleDbContext> dbContextFactory) : IClusterName
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;

    private TrendsRange Range { get; set; } = default!;
    private bool Loading { get; set; }
    private List<Job> Jobs { get; set; } = [];
    private IEnumerable<Job> Filtered { get; set; } = [];
    private IEnumerable<string> Sources { get; set; } = [];
    private IList<string> SelectedSources { get; set => field = value ?? []; } = [];
    private IEnumerable<string> VmIds { get; set; } = [];
    private IList<string> SelectedVmIds { get; set => field = value ?? []; } = [];
    private List<Serie> Series { get; set; } = [];
    private List<CountPoint> Counts { get; set; } = [];
    private List<TrendsPoint> NavigatorData { get; set; } = [];

    private record Job(string VmId, string Source, DateTime Start, bool Status, double Size, double Duration);
    private record Point(DateTime Date, double Size, double Duration);
    private record Serie(string Title, List<Point> Points);
    private record CountPoint(DateTime Date, int Ok, int Failed);

    private static string FormatDuration(double seconds) => TimeSpan.FromSeconds(seconds).Humanize(2, minUnit: TimeUnit.Second);
    private static string FormatDurationShort(double seconds) => TimeSpan.FromSeconds(seconds).Humanize(1, minUnit: TimeUnit.Second);

    private async Task OnRangeChangedAsync(TrendsRange range)
    {
        Range = range;
        Loading = true;
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            var readable = await Helpers.ActionHelper.GetReadableVmIdsAsync(PermissionService, db, ClusterName);

            Jobs = [.. (await db.JobResults.FromClusterName(ClusterName)
                                           .Where(a => a.Start >= range.From && a.Start <= range.To)
                                           .Where(a => readable!.Contains(a.VmId), readable != null)
                                           .Select(a => new { a.VmId, a.Source, a.Start, a.End, a.Status, a.Size })
                                           .ToListAsync())
                       .Select(a => new Job(a.VmId, a.Source, a.Start, a.Status, a.Size,
                                            a.End.HasValue ? (a.End.Value - a.Start).TotalSeconds : 0))];

            Sources = [.. await PermissionService.FilterByNodeAsync(ClusterName, Jobs.Select(a => a.Source).Distinct().Order(), a => a)];
            Jobs = [.. Jobs.Where(a => Sources.Contains(a.Source))];
            SelectedSources = [.. SelectedSources.Where(a => Sources.Contains(a))];
        }
        finally
        {
            Loading = false;
        }

        OnSourcesChanged();
    }

    private IEnumerable<Job> JobsOfSources()
        => SelectedSources.Any()
            ? Jobs.Where(a => SelectedSources.Contains(a.Source))
            : Jobs;

    private void OnSourcesChanged()
    {
        VmIds = [.. JobsOfSources().Select(a => a.VmId).Distinct().OrderBy(a => a.Length).ThenBy(a => a)];
        SelectedVmIds = [.. SelectedVmIds.Where(a => VmIds.Contains(a))];
        BuildSeries();
    }

    private IReadOnlyList<Serie> Top(Func<Point, double> value)
        => TrendSeries.Top(Series,
                           a => a.Points.Average(value),
                           rest => new(L["Others"],
                                       [.. rest.SelectMany(a => a.Points)
                                               .GroupBy(a => a.Date)
                                               .OrderBy(a => a.Key)
                                               .Select(a => new Point(a.Key, a.Average(b => b.Size), a.Average(b => b.Duration)))]));

    private void BuildSeries()
    {
        var jobs = JobsOfSources();

        if (SelectedVmIds.Any())
        {
            jobs = jobs.Where(a => SelectedVmIds.Contains(a.VmId));
            Series = [.. jobs.GroupBy(a => a.VmId)
                             .OrderBy(a => a.Key.Length).ThenBy(a => a.Key)
                             .Select(vm => new Serie(vm.Key,
                                                     [.. vm.GroupBy(a => Range.ToBucket(a.Start))
                                                           .OrderBy(a => a.Key)
                                                           .Select(a => new Point(a.Key, a.Average(b => b.Size), a.Average(b => b.Duration)))]))];
        }
        else
        {
            // Without a choice of VM the charts show the totals of the cluster
            Series = [new(L["Cluster"],
                          [.. jobs.GroupBy(a => Range.ToBucket(a.Start))
                                  .OrderBy(a => a.Key)
                                  .Select(a => new Point(a.Key, a.Sum(b => b.Size), a.Sum(b => b.Duration)))])];
        }

        Filtered = [.. jobs];
        Counts = [.. jobs.GroupBy(a => Range.ToBucket(a.Start))
                         .OrderBy(a => a.Key)
                         .Select(a => new CountPoint(a.Key, a.Count(b => b.Status), a.Count(b => !b.Status)))];
        NavigatorData = [.. Counts.Select(a => new TrendsPoint(a.Date, a.Ok + a.Failed))];
    }
}
