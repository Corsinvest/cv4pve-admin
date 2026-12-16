/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using Corsinvest.ProxmoxVE.Admin.Core.Validators;

namespace Corsinvest.ProxmoxVE.Admin.Core.Models;

public class JobScheduleBase : IJobSchedule
{
    public bool Enabled { get; set; }

    [Required]
    [DisplayName("Cron Schedule")]
    [CronExpressionValidator]
    public string CronExpression { get; set; } = default!;

    // Called at the end of every scheduled run: as it is when the run succeeds, with "/fail" added when it fails
    [Url]
    [StringLength(500)]
    [DisplayName("Ping URL")]
    public string? PingUrl
    {
        get => _pingUrl;
        set => _pingUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private string? _pingUrl;

    [JsonIgnore]
    [NotMapped]
    [DisplayName("Next Execution")]
    public DateTimeOffset? CronNextExecution => Enabled ? CronHelper.NextOccurrence(CronExpression) : null;

    [JsonIgnore]
    [NotMapped]
    [DisplayName("Cron Descriptor")]
    public virtual string CronExpressionDescriptor => CronHelper.GetDescription(CronExpression);

    [JsonIgnore]
    [NotMapped]
    public bool CronExpressionIsValid => CronHelper.IsValid(CronExpression);
}
