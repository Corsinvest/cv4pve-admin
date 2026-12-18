/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Identity;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.Layout;

public partial class ProfileMenu(ThemeService themeService,
                                 ICurrentUserService currentUserService) : IDisposable
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;
    [Parameter] public IEnumerable<ModuleLinkBase> Links { get; set; } = [];

    private string DisplayName { get; set; } = default!;
    private string Email { get; set; } = default!;
    private string? ProfileImageUrl { get; set; }

    protected override async Task OnInitializedAsync()
    {
        themeService.ThemeChanged += OnThemeChanged;

        var user = await currentUserService.GetUserAsync();
        if (user == null) { return; }

        DisplayName = user.DisplayName!;
        Email = user.Email!;
        ProfileImageUrl = user.ProfileImageUrl;

        //await RefreshDataAsync();
    }

    private bool IsDark => ThemeHelper.IsDark(themeService.Theme);

    private void OnClick(RadzenProfileMenuItem item)
    {
        if (item.Value == "Theme")
        {
            themeService.SetTheme(ThemeHelper.GetTheme(ThemeHelper.GetBaseTheme(themeService.Theme!), !IsDark));
            themeService.SetWcag(true);
        }
    }

    private void OnThemeChanged() => StateHasChanged();
    public void Dispose() => themeService.ThemeChanged -= OnThemeChanged;
}
