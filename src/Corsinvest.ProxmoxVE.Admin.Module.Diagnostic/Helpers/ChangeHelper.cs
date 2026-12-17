/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Helpers;

internal static class ChangeHelper
{
    // Marks each issue as new, worsened, improved or unchanged against the previous scan of the cluster, and keeps
    // the date it was first seen. Returns the issues of the previous scan that are gone, null with no previous scan.
    public static async Task<List<JobDetail>?> CompareWithPreviousAsync(ModuleDbContext db, string clusterName, DateTime start, List<JobDetail> details)
    {
        var previous = await GetPreviousAsync(db, clusterName, start);
        if (previous == null) { return null; }

        var current = details.Where(a => !a.IsIgnoredIssue).ToList();
        var (matches, resolved) = Match(previous, current);
        foreach (var item in current)
        {
            if (matches.TryGetValue(item, out var before))
            {
                item.Change = item.Gravity > before.Gravity
                                ? IssueChange.Worsened
                                : item.Gravity < before.Gravity
                                    ? IssueChange.Improved
                                    : IssueChange.Unchanged;
                item.FirstSeen = before.FirstSeen ?? start;
            }
            else
            {
                item.Change = IssueChange.New;
                item.FirstSeen = start;
            }
        }

        return resolved;
    }

    // The issues of the previous scan no longer found in a saved scan: empty when the previous scan is gone
    public static async Task<List<JobDetail>> GetResolvedAsync(ModuleDbContext db, JobResult result)
    {
        var previous = await GetPreviousAsync(db, result.ClusterName, result.Start);
        if (previous == null) { return []; }

        var current = await db.JobDetails.AsNoTracking()
                                         .Where(a => a.JobResult.Id == result.Id && !a.IsIgnoredIssue)
                                         .ToListAsync();
        return Match(previous, current).Resolved;
    }

    // A check that reports one row per resource is matched on its key; one that reports several rows on the same
    // resource (one per CVE, per disk...) is matched on key and description.
    private static (Dictionary<JobDetail, JobDetail> Matches, List<JobDetail> Resolved) Match(List<JobDetail> previous, List<JobDetail> current)
    {
        static IEnumerable<string> Repeated(List<JobDetail> items) => items.GroupBy(a => a.IssueKey).Where(a => a.Count() > 1).Select(a => a.Key);
        HashSet<string> multiple = [.. Repeated(previous), .. Repeated(current)];

        string Key(JobDetail item) => multiple.Contains(item.IssueKey) ? $"{item.IssueKey}|{item.Description}" : item.IssueKey;

        var before = previous.GroupBy(Key).ToDictionary(a => a.Key, a => a.First());
        var matches = new Dictionary<JobDetail, JobDetail>();
        var found = new HashSet<string>();
        foreach (var item in current)
        {
            var key = Key(item);
            if (before.TryGetValue(key, out var match)) { matches[item] = match; }
            found.Add(key);
        }

        return (matches, [.. before.Where(a => !found.Contains(a.Key)).Select(a => a.Value)]);
    }

    private static async Task<List<JobDetail>?> GetPreviousAsync(ModuleDbContext db, string clusterName, DateTime start)
    {
        var previousId = await db.JobResults.FromClusterName(clusterName)
                                            .Where(a => a.Start < start)
                                            .OrderByDescending(a => a.Start)
                                            .Select(a => (int?)a.Id)
                                            .FirstOrDefaultAsync();
        if (previousId == null) { return null; }

        return await db.JobDetails.AsNoTracking()
                                  .Include(a => a.Compliances)
                                  .Where(a => a.JobResult.Id == previousId && !a.IsIgnoredIssue)
                                  .ToListAsync();
    }
}
