/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Identity;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components;

public partial class ActiveSessions(ISessionsInfoTracker sessionsInfoTracker,
                                    IServiceProvider serviceProvider,
                                    ICurrentUserService currentUserService,
                                    DialogService dialogService) : IRefreshableData
{
    [Parameter] public string? UserName { get; set; }

    // Sessions of these users only
    [Parameter] public IReadOnlyCollection<string>? UserNames { get; set; }

    // Users whose sessions the caller may close without the Manage permission
    [Parameter] public IReadOnlyCollection<string>? ManageableUserNames { get; set; }

    private IEnumerable<SessionInfo> Items { get; set; } = [];
    private IList<SessionInfo> SelectedItems { get; set; } = [];
    private RadzenDataGrid<SessionInfo> DataGridRef { get; set; } = default!;

    private bool CanManage { get; set; }

    // Own sessions only, as in the profile, need no permission
    private bool CanAct => CanManage || IsOwnList || ManageableUserNames?.Count > 0;
    private bool IsOwnList => !string.IsNullOrEmpty(UserName) && UserName == currentUserService.UserName;

    protected override async Task OnInitializedAsync()
    {
        CanManage = await HasPermissionAsync(SessionPermissions.Manage);
        await RefreshDataAsync();
    }

    private async Task<bool> CanActOnSelectedAsync()
        => SelectedItems.All(a => a.UserName == currentUserService.UserName)
            || (ManageableUserNames != null && SelectedItems.All(a => ManageableUserNames.Contains(a.UserName)))
            || await HasPermissionAsync(SessionPermissions.Manage);

    public Task RefreshDataAsync()
    {
        Items = sessionsInfoTracker.Sessions.Where(a => a.UserName == UserName, !string.IsNullOrEmpty(UserName))
                                            .Where(a => UserNames!.Contains(a.UserName), UserNames != null);
        return Task.CompletedTask;
    }

    private async Task LogoutAsync()
    {
        if (!await CanActOnSelectedAsync()) { return; }

        var sessionHubService = serviceProvider.GetService<ISessionHubService>();
        if (sessionHubService != null
            && await dialogService.ConfirmAsync(L["Are you sure?"], L["Logout session"], true))
        {
            foreach (var item in SelectedItems.Where(a => !string.IsNullOrEmpty(a.HubConnectionId)))
            {
                await sessionHubService.ForceLogoutAsync(item.HubConnectionId!, L["Your session has been terminated by an administrator"]);
            }

            SelectedItems.Clear();
            await DataGridRef.Reload();
        }
    }

    private async Task SendMessageAsync()
    {
        if (!await CanActOnSelectedAsync()) { return; }

        await dialogService.OpenSideExAsync<SendMessageDialog>(L["Send Message"],
                                                                  new()
                                                                  {
                                                                      [nameof(SendMessageDialog.HubConnectionIds)] = SelectedItems.Where(a => !string.IsNullOrEmpty(a.HubConnectionId))
                                                                                                                              .Select(a => a.HubConnectionId!)
                                                                                                                              .ToList()
                                                                  },
                                                                  new());
    }
}
