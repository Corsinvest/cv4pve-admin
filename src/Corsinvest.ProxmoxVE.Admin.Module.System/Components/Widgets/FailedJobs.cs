/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Web;
using Corsinvest.ProxmoxVE.Admin.Core.Components.Widgets;
using Hangfire;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.Components.Widgets;

public partial class FailedJobs(IAdminService adminService, ISettingsService settingsService)
    : WidgetThumbDetailsBase<object>(adminService, settingsService)
{
    private const int MaxItems = 10;

    protected override async Task RefreshDataAsyncInt()
    {
        if (!await PermissionService.HasAsync(ApplicationHelper.AllClusterName, BackgroundJobs.Permissions.Dashboard))
        {
            Items = [];
            Count = 0;
            Status = WidgetState.NotConfigured;
            Message = L["Not allowed"];
            return;
        }

        var monitor = JobStorage.Current.GetMonitoringApi();
        var url = $"{UrlHelper.SystemUrl}/{HttpUtility.UrlEncode("Background Jobs").ToLowerInvariant()}";

        Count = (int)monitor.FailedCount();
        Items = [.. monitor.FailedJobs(0, MaxItems)
                           .Select(a => new Data($"{a.Value.FailedAt?.ToLocalTime():yyyy-MM-dd HH:mm} {a.Value.Job?.Method.Name}: {a.Value.ExceptionMessage}", 1, url))];
        Status = Count > 0 ? WidgetState.Issues : WidgetState.Ok;
        Message = Count > 0
                    ? L["{0} failed jobs", Count]
                    : L["No failed jobs"];
    }
}
