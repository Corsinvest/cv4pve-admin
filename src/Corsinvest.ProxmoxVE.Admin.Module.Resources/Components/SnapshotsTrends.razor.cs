/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components;
using Corsinvest.ProxmoxVE.Api.Shared.Utils;
using Humanizer;

namespace Corsinvest.ProxmoxVE.Admin.Module.Resources.Components;

public partial class SnapshotsTrends : AdminComponentBase
{
    [Parameter, EditorRequired] public IEnumerable<Snapshots.Data> Items { get; set; } = [];
    [Parameter] public IReadOnlyDictionary<long, string> VmNames { get; set; } = new Dictionary<long, string>();
    [Parameter] public bool Loading { get; set; }

    private TrendsRange Range { get; set; } = default!;
    private IEnumerable<Snapshots.Data> _items = [];
    private List<Snapshots.Data> InRange { get; set; } = [];
    private IEnumerable<Snapshots.Data> Filtered { get; set; } = [];
    private IEnumerable<Storage> Storages { get; set; } = [];
    private IList<Storage> SelectedStorages { get; set => field = value ?? []; } = [];
    private IEnumerable<long> VmIds { get; set; } = [];
    private IList<long> SelectedVmIds { get; set => field = value ?? []; } = [];
    private List<Serie> Series { get; set; } = [];
    private List<CountPoint> Counts { get; set; } = [];
    private List<TrendsPoint> NavigatorData { get; set; } = [];

    private record Storage(string Host, string Space)
    {
        public string FullName => $"{Host} - {Space}";
    }

    private record Point(DateTime Date, double Size);
    private record Serie(string Title, string Name, List<Point> Points);
    private record CountPoint(DateTime Date, int Snapshots, int Replications);

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_items, Items)) { return; }
        _items = Items;
        if (Range != null) { Filter(); }
    }

    private void OnRangeChanged(TrendsRange range)
    {
        Range = range;
        Filter();
    }

    private void Filter()
    {
        InRange = [.. _items.Where(a => a.Date >= Range.From && a.Date <= Range.To)];
        Storages = [.. InRange.Select(a => new Storage(a.Host, a.Space)).Distinct().OrderBy(a => a.FullName)];
        SelectedStorages = [.. SelectedStorages.Where(a => Storages.Contains(a))];
        OnStoragesChanged();
    }

    private IEnumerable<Snapshots.Data> ByStorage()
        => SelectedStorages.Any()
            ? InRange.Where(a => SelectedStorages.Contains(new Storage(a.Host, a.Space)))
            : InRange;

    private void OnStoragesChanged()
    {
        VmIds = [.. ByStorage().Select(a => a.VmId).Distinct().Order()];
        SelectedVmIds = [.. SelectedVmIds.Where(a => VmIds.Contains(a))];
        BuildSeries();
    }

    private string VmName(long vmId) => VmNames.GetValueOrDefault(vmId, vmId.ToString());

    private IReadOnlyList<Serie> Top()
        => TrendSeries.Top(Series,
                           a => a.Points.Sum(b => b.Size),
                           rest => new(L["Others"], L["Others"],
                                       [.. rest.SelectMany(a => a.Points)
                                               .GroupBy(a => a.Date)
                                               .OrderBy(a => a.Key)
                                               .Select(a => new Point(a.Key, a.Average(b => b.Size)))]));

    private void BuildSeries()
    {
        var items = ByStorage();
        if (SelectedVmIds.Any())
        {
            items = items.Where(a => SelectedVmIds.Contains(a.VmId));
            Series = [.. items.GroupBy(a => a.VmId)
                              .OrderBy(a => a.Key)
                              .Select(vm => new Serie(vm.Key.ToString(),
                                                      VmName(vm.Key),
                                                      [.. vm.GroupBy(a => Range.ToBucket(a.Date))
                                                            .OrderBy(a => a.Key)
                                                            .Select(a => new Point(a.Key, a.Sum(b => b.SnapshotSize)))]))];
        }
        else
        {
            // Without a choice of VM the charts show the totals of the cluster
            Series = [new(L["Cluster"], L["Cluster"],
                          [.. items.GroupBy(a => Range.ToBucket(a.Date))
                                   .OrderBy(a => a.Key)
                                   .Select(a => new Point(a.Key, a.Sum(b => b.SnapshotSize)))])];
        }

        Filtered = [.. items];
        Counts = [.. Filtered.GroupBy(a => Range.ToBucket(a.Date))
                             .OrderBy(a => a.Key)
                             .Select(a => new CountPoint(a.Key, a.Count(b => !b.ForReplication), a.Count(b => b.ForReplication)))];
        NavigatorData = [.. Counts.Select(a => new TrendsPoint(a.Date, a.Snapshots + a.Replications))];
    }

    private string FormatOldest()
        => Filtered.Any()
            ? (DateTime.UtcNow - Filtered.Min(a => a.Date)).Humanize(1, minUnit: TimeUnit.Hour)
            : "-";
}
