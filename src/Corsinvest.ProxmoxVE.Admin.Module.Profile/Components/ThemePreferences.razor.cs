/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Configuration;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Admin.Core.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;

namespace Corsinvest.ProxmoxVE.Admin.Module.Profile.Components;

public partial class ThemePreferences(IWebHostEnvironment webHostEnvironment) : ISettingsParameter<UserSettings>
{
    [Parameter] public UserSettings Settings { get; set; } = default!;
    [Parameter] public EventCallback<UserSettings> SettingsChanged { get; set; }

    private record ThemeOption(string Value, string Text);
    private IEnumerable<ThemeOption> Themes { get; set; } = [];

    protected override void OnInitialized()
        => Themes = [new(string.Empty, L["System default"]),
                     .. ThemeHelper.GetThemes(webHostEnvironment.WebRootFileProvider)
                                   .Select(a => new ThemeOption(a, ThemeHelper.GetDisplayName(a)))];
}
