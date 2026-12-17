/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components;
using Humanizer;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;

namespace Corsinvest.ProxmoxVE.Admin.Module.BackupAnalytics.Components;

public partial class Trends(IDbContextFactory<ModuleDbContext> dbContextFactory,
                            IAdminService adminService) : IClusterName
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;

    private TrendsRange Range { get; set; } = default!;
    private bool Loading { get; set; }
    private List<Job> Jobs { get; set; } = [];
    private IEnumerable<Job> Filtered { get; set; } = [];
    private IEnumerable<StorageBackup> Storages { get; set; } = [];
    private IList<StorageBackup> SelectedStorages { get; set => field = value ?? []; } = [];
    private IEnumerable<string> VmIds { get; set; } = [];
    private IList<string> SelectedVmIds { get; set => field = value ?? []; } = [];
    private List<Serie> Series { get; set; } = [];
    private List<CountPoint> Counts { get; set; } = [];
    private List<TrendsPoint> NavigatorData { get; set; } = [];
    private Dictionary<string, string> VmNames { get; set; } = [];

    private record StorageBackup(string Node, string Storage)
    {
        public string FullName => $"{Node} - {Storage}";
    }

    private record Job(string VmId, string Node, string Storage, DateTime Start, bool Status, double Size, double Duration, double Speed);
    private record Point(DateTime Date, double Size, double Speed, double Duration);
    private record Serie(string Title, string Name, List<Point> Points);
    private record CountPoint(DateTime Date, int Ok, int Failed);

    private static string FormatDuration(double seconds) => TimeSpan.FromSeconds(seconds).Humanize(2, minUnit: TimeUnit.Second);
    private static string FormatDurationShort(double seconds) => TimeSpan.FromSeconds(seconds).Humanize(1, minUnit: TimeUnit.Second);
    private static string FormatSpeed(double bytesPerSecond) => ByteSize.FromBytes(bytesPerSecond).Per(TimeSpan.FromSeconds(1)).Humanize();

    private async Task OnRangeChangedAsync(TrendsRange range)
    {
        Range = range;
        Loading = true;
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            var readable = await Helpers.ActionHelper.GetReadableVmIdsAsync(PermissionService, db, ClusterName);

            var rows = await db.JobResults.Where(a => a.TaskResult.ClusterName == ClusterName
                                                         && a.Start >= range.From && a.Start <= range.To)
                                          .Where(a => readable!.Contains(a.VmId), readable != null)
                                          .Select(a => new
                                          {
                                              a.VmId,
                                              a.TaskResult.Node,
                                              a.TaskResult.Storage,
                                              Start = a.Start!.Value,
                                              a.End,
                                              a.Status,
                                              a.Size,
                                              a.TransferSize
                                          })
                                          .ToListAsync();

            Jobs = [.. rows.Select(a =>
            {
                var duration = a.End.HasValue ? (a.End.Value - a.Start).TotalSeconds : 0;
                return new Job(a.VmId, a.Node ?? string.Empty, a.Storage ?? string.Empty, a.Start, a.Status, a.Size, duration,
                               duration > 0 ? a.TransferSize / duration : 0);
            })];

            Storages = await PermissionService.FilterByStorageAsync(ClusterName,
                                                                    Jobs.Select(a => new StorageBackup(a.Node, a.Storage)).Distinct().OrderBy(a => a.FullName),
                                                                    a => a.Storage);
            Storages = [.. Storages];
            Jobs = [.. Jobs.Where(a => Storages.Contains(new StorageBackup(a.Node, a.Storage)))];
            SelectedStorages = [.. SelectedStorages.Where(a => Storages.Contains(a))];

            VmNames = (await adminService[ClusterName].CachedData.GetResourcesAsync(false))
                        .Where(a => a.ResourceType == ClusterResourceType.Vm)
                        .ToDictionary(a => a.VmId.ToString(), a => $"{a.VmId} - {a.Name}");
        }
        finally
        {
            Loading = false;
        }

        OnStoragesChanged();
    }

    private void OnStoragesChanged()
    {
        var jobs = SelectedStorages.Any()
                    ? Jobs.Where(a => SelectedStorages.Contains(new StorageBackup(a.Node, a.Storage)))
                    : Jobs;

        VmIds = [.. jobs.Select(a => a.VmId).Distinct().OrderBy(a => a.Length).ThenBy(a => a)];
        SelectedVmIds = [.. SelectedVmIds.Where(a => VmIds.Contains(a))];
        BuildSeries();
    }

    private IReadOnlyList<Serie> Top(Func<Point, double> value)
        => TrendSeries.Top(Series,
                           a => a.Points.Average(value),
                           rest => new(L["Others"], L["Others"],
                                       [.. rest.SelectMany(a => a.Points)
                                               .GroupBy(a => a.Date)
                                               .OrderBy(a => a.Key)
                                               .Select(a => new Point(a.Key, a.Average(b => b.Size), a.Average(b => b.Speed), a.Average(b => b.Duration)))]));

    private void BuildSeries()
    {
        var jobs = SelectedStorages.Any()
                    ? Jobs.Where(a => SelectedStorages.Contains(new StorageBackup(a.Node, a.Storage)))
                    : Jobs;

        if (SelectedVmIds.Any())
        {
            jobs = jobs.Where(a => SelectedVmIds.Contains(a.VmId));
            Series = [.. jobs.GroupBy(a => a.VmId)
                             .OrderBy(a => a.Key.Length).ThenBy(a => a.Key)
                             .Select(vm => new Serie(vm.Key,
                                                     VmNames.GetValueOrDefault(vm.Key, vm.Key),
                                                     [.. vm.GroupBy(a => Range.ToBucket(a.Start))
                                                           .OrderBy(a => a.Key)
                                                           .Select(a => new Point(a.Key,
                                                                                  a.Average(b => b.Size),
                                                                                  a.Average(b => b.Speed),
                                                                                  a.Average(b => b.Duration)))]))];
        }
        else
        {
            // Without a choice of VM the charts show the totals of the cluster
            Series = [new(L["Cluster"], L["Cluster"],
                          [.. jobs.GroupBy(a => Range.ToBucket(a.Start))
                                  .OrderBy(a => a.Key)
                                  .Select(a => new Point(a.Key,
                                                         a.Sum(b => b.Size),
                                                         a.Where(b => b.Speed > 0).Select(b => b.Speed).DefaultIfEmpty().Average(),
                                                         a.Sum(b => b.Duration)))])];
        }

        Filtered = [.. jobs];
        Counts = [.. jobs.GroupBy(a => Range.ToBucket(a.Start))
                         .OrderBy(a => a.Key)
                         .Select(a => new CountPoint(a.Key, a.Count(b => b.Status), a.Count(b => !b.Status)))];
        NavigatorData = [.. Counts.Select(a => new TrendsPoint(a.Date, a.Ok + a.Failed))];
    }
}
