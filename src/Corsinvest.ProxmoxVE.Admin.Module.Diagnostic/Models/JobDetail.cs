/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Diagnostic.Api;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Models;

public class JobDetail : IId, IDescription
{
    public int Id { get; set; }
    [Required] public JobResult JobResult { get; set; } = default!;
    public string IdResource { get; set; } = default!;
    public string ErrorCode { get; set; } = default!;
    public DiagnosticResultContext Context { get; set; }
    public string Description { get; set; } = default!;
    public DiagnosticResultGravity Gravity { get; set; }
    public bool IsIgnoredIssue { get; set; }
    public string SubContext { get; internal set; } = default!;
    public List<JobDetailCompliance> Compliances { get; set; } = [];

    /// <summary>
    /// Compared with the previous scan of the cluster; null when there was no previous scan.
    /// </summary>
    public IssueChange? Change { get; set; }

    /// <summary>
    /// Start of the first scan in a row that found the issue.
    /// </summary>
    public DateTime? FirstSeen { get; set; }

    /// <summary>
    /// The same check on the same resource in two scans. A warning and a critical with the same number are the two
    /// thresholds of one check (WN0027 and CN0027); the description is left out, it carries values that change between scans.
    /// </summary>
    public string IssueKey => $"{(ErrorCode.StartsWith('C') ? "W" + ErrorCode[1..] : ErrorCode)}|{IdResource}|{Context}|{SubContext}";
}
