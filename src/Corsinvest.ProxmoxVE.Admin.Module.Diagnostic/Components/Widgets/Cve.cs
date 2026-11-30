/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components.Widgets;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Services;
using Corsinvest.ProxmoxVE.Diagnostic.Api;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Components.Widgets;

public partial class Cve(IDbContextFactory<ModuleDbContext> dbContextFactory,
                         IAdminService adminService,
                         ISettingsService settingsService,
                         IDiagnosticService diagnosticService) : WidgetThumbDetailsBase<object>(adminService, settingsService)
{
    private const string CveSubContext = "CVE";

    protected override async Task RefreshDataAsyncInt()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();

        var requested = GetRequestedClusterNames();
        var withData = await db.JobResults
                               .Where(a => requested.Contains(a.ClusterName))
                               .Select(a => a.ClusterName)
                               .Distinct()
                               .ToListAsync();

        var clusterNames = GetClusterNames<Module, Settings>().Union(withData).ToList();
        if (clusterNames.Count == 0)
        {
            SetNotConfigured(L["Module not configured!"]);
            return;
        }

        var cveClusterNames = clusterNames.Where(a => SettingsService.GetForModule<Module, Settings>(a).ApiSettings.Cve is { NvdEnabled: true } or { DebianTrackerEnabled: true })
                                          .ToList();
        if (cveClusterNames.Count == 0)
        {
            SetNotConfigured(L["CVE check disabled"]);
            return;
        }

        var allResults = new List<Data>();
        DateTime? latestScan = null;

        foreach (var clusterName in cveClusterNames)
        {
            var lastJob = await db.JobResults
                                  .Where(a => a.ClusterName == clusterName)
                                  .OrderByDescending(a => a.Start)
                                  .Select(a => new { a.Id, a.Start })
                                  .FirstOrDefaultAsync();
            if (lastJob is null || lastJob.Id <= 0) { continue; }

            if (latestScan is null || lastJob.Start > latestScan) { latestScan = lastJob.Start; }

            var scanUrl = $"{UrlHelper.ModuleUrl("diagnostic", clusterName)}/scans?Id={lastJob.Id}";

            var clusterResults = await db.JobDetails
                                         .Where(a => a.JobResult.Id == lastJob.Id
                                                     && a.SubContext == CveSubContext
                                                     && !a.IsIgnoredIssue
                                                     && (a.Gravity == DiagnosticResultGravity.Warning
                                                         || a.Gravity == DiagnosticResultGravity.Critical))
                                         .GroupBy(a => new { a.IdResource, a.Context })
                                         .Select(a => new { a.Key.Context, a.Key.IdResource, Count = a.Count() })
                                         .ToListAsync();

            allResults.AddRange(clusterResults.Select(r => new Data(diagnosticService.GetResourceLabel(r.IdResource, r.Context, clusterName),
                                                                    r.Count,
                                                                    scanUrl)));
        }

        Items = [.. allResults];
        Count = Items.Sum(a => a.Count);
        Status = Count > 0 ? WidgetState.Issues : WidgetState.Ok;
        Message = latestScan.HasValue
                    ? L["Last scan: {0}", latestScan.Value.ToLocalTime().ToString("g")]
                    : L["No scan yet"];
    }

    private void SetNotConfigured(string message)
    {
        Status = WidgetState.NotConfigured;
        Count = 0;
        Items = [];
        Message = message;
    }
}
