/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Net.Mime;
using System.Text.Json;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Admin.Core.Notifier;
using Corsinvest.ProxmoxVE.Admin.Core.TaskTracking;
using Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Services;
using Corsinvest.ProxmoxVE.Diagnostic.Api;
using Microsoft.AspNetCore.WebUtilities;
using DiagnosticApiSettings = Corsinvest.ProxmoxVE.Diagnostic.Api.Settings;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Helpers;

internal class ActionHelper : BaseActionHelper<Module, Settings, DataChangedNotification>
{
    // A copy, so the saved settings never get the cache folder: one folder in the data path for every cluster.
    private static DiagnosticApiSettings GetEngineSettings(DiagnosticApiSettings settings)
    {
        var copy = JsonSerializer.Deserialize<DiagnosticApiSettings>(JsonSerializer.Serialize(settings, DiagnosticApiSettings.JsonOptions),
                                                                     DiagnosticApiSettings.JsonOptions)!;
        if (string.IsNullOrWhiteSpace(copy.Cve.CacheDirectory))
        {
            copy.Cve.CacheDirectory = Path.Combine(ApplicationHelper.ModulesPath, "diagnostic", "cve");
        }

        return copy;
    }

    public static async Task ScanAsync(IServiceScope scope, string clusterName)
    {
        var logger = scope.GetLoggerFactory().CreateLogger<ActionHelper>();
        var auditService = scope.GetAuditService();
        var settings = GetModuleSettings(scope, clusterName);
        var taskTracker = scope.GetRequiredService<ITaskTrackerService>();
        var httpClientFactory = scope.GetRequiredService<IHttpClientFactory>();

        await using var taskScope = await taskTracker.StartAsync($"Diagnostic scan [{clusterName}]", clusterName, GetModule(scope).Name);
        try
        {
            using (logger.LogTimeOperation(LogLevel.Information, true, "Execute diagnostic for cluster '{clusterName}'", clusterName))
            {
                await using var db = await scope.GetDbContextAsync<ModuleDbContext>();

                taskScope.Item.Phase = "Loading ignored issues";
                taskScope.Log($"Loading ignored issues for cluster {clusterName}");

                var ignoreRules = (await db.IgnoredIssues
                                           .FromClusterName(clusterName)
                                           .AsNoTracking()
                                           .ToListAsync())
                                           .ConvertAll(a => a.ToRule());

                taskScope.Log($"Loaded {ignoreRules.Count} ignored issue(s)");

                var now = DateTime.UtcNow;

                taskScope.Item.Phase = "Analyzing cluster";
                taskScope.Log($"Analyzing cluster {clusterName}");

                var client = await scope.GetClusterClient(clusterName).GetPveClientAsync();
                var analyzeStart = DateTime.UtcNow;
                var details = (await new DiagnosticEngine(client, GetEngineSettings(settings.ApiSettings), httpClientFactory.CreateClient())
                                        .AnalyzeAsync(ignoreRules))
                                        .Select(a => new JobDetail
                                        {
                                            IdResource = a.Id,
                                            ErrorCode = a.ErrorCode,
                                            Context = a.Context,
                                            Description = a.Description,
                                            Gravity = a.Gravity,
                                            IsIgnoredIssue = a.IsIgnoredIssue,
                                            SubContext = a.SubContext,
                                            Compliances = [.. a.Compliance.Select(c => new JobDetailCompliance
                                            {
                                                Standard = c.Standard,
                                                ControlId = c.ControlId,
                                            })],
                                        })
                                        .ToList();

                int Count(DiagnosticResultGravity gravity) => details.Count(a => a.Gravity == gravity && !a.IsIgnoredIssue);

                taskScope.Log($"Analysis completed in {(DateTime.UtcNow - analyzeStart).TotalSeconds:F1}s: {details.Count} check(s), Critical={Count(DiagnosticResultGravity.Critical)}, Warning={Count(DiagnosticResultGravity.Warning)}, Info={Count(DiagnosticResultGravity.Info)}");

                taskScope.Item.Phase = "Comparing with the previous scan";
                var resolvedDetails = await ChangeHelper.CompareWithPreviousAsync(db, clusterName, now, details);
                var resolved = resolvedDetails?.Count;
                taskScope.Log(resolved == null
                                ? "No previous scan to compare with"
                                : $"Compared with the previous scan: {details.Count(a => a.Change == IssueChange.New && !a.IsIgnoredIssue)} new, {details.Count(a => a.Change == IssueChange.Worsened && !a.IsIgnoredIssue)} worsened, {resolved} resolved");

                taskScope.Item.Phase = "Saving results";
                taskScope.Log("Saving results");

                var jobResult = new JobResult
                {
                    ClusterName = clusterName,
                    Start = now,
                    End = DateTime.UtcNow,
                    Details = details,
                    Critical = Count(DiagnosticResultGravity.Critical),
                    Info = Count(DiagnosticResultGravity.Info),
                    Warning = Count(DiagnosticResultGravity.Warning),
                    Resolved = resolved
                };

                await db.JobResults.AddAsync(jobResult);
                await db.SaveChangesAsync();
                taskScope.Log($"Saved scan result ID {jobResult.Id}");

                taskScope.Item.ReferenceId = jobResult.Id.ToString();
                taskScope.Item.DetailUrl = QueryHelpers.AddQueryString(GetModule(scope).LinkMain!.GetRealUrl(clusterName),
                                                                       nameof(Components.Scans.Id),
                                                                       jobResult.Id.ToString());

                //delete old
                var ids = await db.JobResults.FromClusterName(clusterName)
                                             .OrderByDescending(a => a.Start)
                                             .Skip(settings.Keep)
                                             .Select(a => a.Id)
                                             .ToListAsync();

                if (ids.Count > 0)
                {
                    var deleted = await db.JobResults.Where(a => ids.Contains(a.Id)).ExecuteDeleteAsync();
                    taskScope.Log($"Deleted {deleted} old scan result(s) (keep={settings.Keep})");
                }

                //send notification
                taskScope.Item.Phase = "Sending notifications";
                if (settings.NotifierConfigurations?.Any() is true)
                {
                    taskScope.Log($"Sending notification (PDF={settings.NotifyPdf}, Excel={settings.NotifyExcel})");
                    var diagnosticService = scope.GetRequiredService<IDiagnosticService>();

                    var resultForReport = new JobResult
                    {
                        ClusterName = clusterName,
                        Start = now,
                        Details = details,
                        Critical = Count(DiagnosticResultGravity.Critical),
                        Info = Count(DiagnosticResultGravity.Info),
                        Warning = Count(DiagnosticResultGravity.Warning),
                        Resolved = resolved,
                        ResolvedDetails = resolvedDetails ?? []
                    };

                    var attachments = new List<Attachment>();
                    Stream? pdfStream = null;
                    Stream? excelStream = null;
                    try
                    {
                        if (settings.NotifyPdf)
                        {
                            pdfStream = diagnosticService.GenerateReport(resultForReport, ReportFormat.Pdf);
                            attachments.Add(new(pdfStream, "Diagnostic.pdf", MediaTypeNames.Application.Pdf));
                        }

                        if (settings.NotifyExcel)
                        {
                            excelStream = diagnosticService.GenerateReport(resultForReport, ReportFormat.Excel);
                            attachments.Add(new(excelStream, "Diagnostic.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
                        }

                        var appSettings = scope.GetSettingsService().GetAppSettings();
                        var L = scope.GetRequiredService<IStringLocalizer<ActionHelper>>();

                        var critical = Count(DiagnosticResultGravity.Critical);
                        var warning = Count(DiagnosticResultGravity.Warning);
                        var info = Count(DiagnosticResultGravity.Info);

                        // One line of plain text, no markup and no line breaks: the same body
                        // reaches a mailbox (where the SMTP provider sends it as HTML, so a \n
                        // would be swallowed), a webhook payload and whatever Apprise forwards it
                        // to — usually a chat message.
                        //
                        // Said here rather than left to the attachment: on a phone, or in a chat
                        // client, the report is not opened. These counts are what decides whether
                        // anyone opens it at all.
                        var body = critical + warning + info == 0
                            ? L["No issues found on cluster '{0}'.", clusterName]
                            : attachments.Count > 0
                                ? L["Cluster '{0}': {1} critical, {2} warning, {3} info. See the attached report for details.",
                                    clusterName, critical, warning, info]
                                : L["Cluster '{0}': {1} critical, {2} warning, {3} info.",
                                    clusterName, critical, warning, info];

                        var changes = resolved == null
                                        ? string.Empty
                                        : " " + L["Since the previous scan: {0} new, {1} worsened, {2} resolved.",
                                                  details.Count(a => a.Change == IssueChange.New && !a.IsIgnoredIssue),
                                                  details.Count(a => a.Change == IssueChange.Worsened && !a.IsIgnoredIssue),
                                                  resolved];

                        await scope.GetNotifierService().SendAsync(settings.NotifierConfigurations, new()
                        {
                            Subject = L["{0} - Diagnostic result of cluster '{1}'", appSettings.AppName, clusterName],
                            // Local time: the subject line and the mail header show it that way,
                            // and now is UTC.
                            Body = $"{body}{changes} {L["Scan completed on {0}.", now.ToLocalTime()]}",

                            // Carries the worst finding, so a provider that colours or routes by
                            // severity can tell a clean scan from one with critical issues.
                            Severity = critical > 0
                                        ? NotifierMessageSeverity.Error
                                        : warning > 0
                                            ? NotifierMessageSeverity.Warning
                                            : info > 0
                                                ? NotifierMessageSeverity.Info
                                                : NotifierMessageSeverity.Success,

                            Attachments = attachments
                        });
                    }
                    finally
                    {
                        if (pdfStream != null) { await pdfStream.DisposeAsync(); }
                        if (excelStream != null) { await excelStream.DisposeAsync(); }
                    }
                }

                var totalIssues = details.Count(a => !a.IsIgnoredIssue);
                var contextCounts = details.Where(a => !a.IsIgnoredIssue)
                                          .GroupBy(a => a.Context)
                                          .Select(g => $"{g.Key}: {g.Count()}")
                                          .JoinAsString(", ");

                await auditService.LogAsync("Diagnostic.Scan",
                                            true,
                                            $"Cluster: {clusterName}, " +
                                            $"Issues: {totalIssues} ({contextCounts}), " +
                                            $"Critical: {Count(DiagnosticResultGravity.Critical)}, " +
                                            $"Warning: {Count(DiagnosticResultGravity.Warning)}, " +
                                            $"Info: {Count(DiagnosticResultGravity.Info)}");

                taskScope.Log($"Issues: {totalIssues}, Critical: {Count(DiagnosticResultGravity.Critical)}, Warning: {Count(DiagnosticResultGravity.Warning)}");
                await PublishDataChangedAsync(scope);
            }
        }
        catch (Exception ex)
        {
            taskScope.Item.Status = TaskItemStatus.Failed;
            taskScope.Log(ex.ToString(), LogLevel.Error);
            throw;
        }
    }
}
