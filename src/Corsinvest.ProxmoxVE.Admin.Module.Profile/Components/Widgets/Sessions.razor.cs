/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Admin.Core.Models;
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using System.Web;
using Microsoft.AspNetCore.Components;

namespace Corsinvest.ProxmoxVE.Admin.Module.Profile.Components.Widgets;

public partial class Sessions(ISessionsInfoTracker sessionsInfoTracker, ICurrentUserService currentUserService) : AdminComponentBase, IModuleWidget<object>
{
    [Parameter] public object Settings { get; set; } = default!;
    [Parameter] public EventCallback<object> SettingsChanged { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = [];
    [Parameter] public bool InEditing { get; set; }

    private List<SessionInfo> Items { get; set; } = [];

    private static string ActiveSessionsUrl
        => $"{UrlHelper.ModuleUrl("profile", ApplicationHelper.AllClusterName)}/{HttpUtility.UrlEncode("Active Sessions").ToLowerInvariant()}";

    protected override Task OnInitializedAsync() => RefreshDataAsync();

    public Task RefreshDataAsync()
    {
        Items = [.. sessionsInfoTracker.Sessions.Where(a => a.UserName == currentUserService.UserName && a.Status == SessionStatus.Online)
                                                .OrderByDescending(a => a.LastActivity)];
        return Task.CompletedTask;
    }
}
