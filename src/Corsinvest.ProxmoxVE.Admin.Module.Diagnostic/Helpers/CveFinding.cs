/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Text.RegularExpressions;
using Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Models;
using Corsinvest.ProxmoxVE.Diagnostic.Api;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Helpers;

/// <summary>Kind of a CVE finding of the diagnostic.</summary>
public enum CveFindingKind
{
    /// <summary>A pending update fixes the CVEs (CN0049, WN0049).</summary>
    FixedByUpdate,

    /// <summary>Debian has not fixed the CVEs yet (WN0050, IN0050).</summary>
    NotFixedYet,

    /// <summary>CVE of Proxmox VE itself, from the NVD (CN0042, WN0042).</summary>
    ProxmoxVe,
}

/// <summary>
/// A CVE finding read back from the text of the diagnostic: the library writes the package first
/// ("openssl: update from ... to ... fixes 12 CVE: CVE-..."), so the page can group by package.
/// </summary>
public sealed partial record CveFinding(string Node,
                                        string Code,
                                        DiagnosticResultGravity Gravity,
                                        CveFindingKind Kind,
                                        string Package,
                                        string? Update,
                                        int CveCount,
                                        bool KnownExploited,
                                        IReadOnlyList<string> Cves,
                                        string Description)
{
    // TEMP-... is the id the Debian Security Tracker gives to a problem that has no CVE yet.
    [GeneratedRegex(@"CVE-\d{4}-\d{4,}|TEMP-\d+-[0-9A-F]+")]
    private static partial Regex CveIdRegex();

    public IssueChange? Change { get; init; }
    public DateTime? FirstSeen { get; init; }

    [GeneratedRegex(@"^\S+: update from (?<old>\S+) to (?<new>\S+) fixes (?<count>\d+) CVE")]
    private static partial Regex FixedRegex();

    [GeneratedRegex(@"^\S+: (?<count>\d+) CVE without a fix")]
    private static partial Regex OpenRegex();

    /// <summary>The finding, or null when the code is not a CVE finding.</summary>
    public static CveFinding? Parse(string node, string code, DiagnosticResultGravity gravity, string description)
    {
        var cves = CveIdRegex().Matches(description).Select(a => a.Value).Distinct().ToList();
        var knownExploited = description.Contains("known exploited", StringComparison.Ordinal);
        var package = description.Split(':', 2)[0].Trim();

        switch (code)
        {
            case "CN0049" or "WN0049":
                var fixedMatch = FixedRegex().Match(description);
                return new(node,
                           code,
                           gravity,
                           CveFindingKind.FixedByUpdate,
                           package,
                           fixedMatch.Success ? $"{fixedMatch.Groups["old"].Value} to {fixedMatch.Groups["new"].Value}" : null,
                           fixedMatch.Success ? int.Parse(fixedMatch.Groups["count"].Value) : cves.Count,
                           knownExploited,
                           cves,
                           description);

            case "WN0050" or "IN0050":
                var openMatch = OpenRegex().Match(description);
                return new(node,
                           code,
                           gravity,
                           CveFindingKind.NotFixedYet,
                           package,
                           null,
                           openMatch.Success ? int.Parse(openMatch.Groups["count"].Value) : cves.Count,
                           knownExploited,
                           cves,
                           description);

            case "CN0042" or "WN0042":
                return new(node, code, gravity, CveFindingKind.ProxmoxVe, "pve-manager", null, cves.Count, false, cves, description);

            default:
                return null;
        }
    }

    /// <summary>Page of the CVE: the Debian Security Tracker for Debian packages, the NVD for Proxmox VE.</summary>
    public string GetCveUrl(string cve)
        => Kind == CveFindingKind.ProxmoxVe
            ? $"https://nvd.nist.gov/vuln/detail/{cve}"
            : $"https://security-tracker.debian.org/tracker/{cve}";
}
