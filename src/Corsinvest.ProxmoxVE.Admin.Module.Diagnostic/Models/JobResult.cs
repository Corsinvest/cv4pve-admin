/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.ComponentModel.DataAnnotations.Schema;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Models;

public class JobResult : IClusterName, IId
{
    public int Id { get; set; }
    [Required] public string ClusterName { get; set; } = default!;
    public int Warning { get; set; }
    public int Critical { get; set; }
    public int Info { get; set; }
    public DateTime Start { get; set; }
    public DateTime? End { get; set; }

    /// <summary>
    /// Issues of the previous scan of the cluster no longer found; null when there was no previous scan.
    /// </summary>
    public int? Resolved { get; set; }

    public TimeSpan Duration
        => End.HasValue
            ? (End - Start).Value
            : TimeSpan.Zero;

    public List<JobDetail> Details { get; set; } = [];

    /// <summary>
    /// Issues of the previous scan no longer found, filled for the reports: not saved.
    /// </summary>
    [NotMapped] public List<JobDetail> ResolvedDetails { get; set; } = [];
}
