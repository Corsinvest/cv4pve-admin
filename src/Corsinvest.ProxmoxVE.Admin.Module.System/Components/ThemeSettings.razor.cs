/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Microsoft.AspNetCore.Hosting;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.Components;

public partial class ThemeSettings(IWebHostEnvironment webHostEnvironment) : ISettingsParameter<AppSettings>
{
    [Parameter] public AppSettings Settings { get; set; } = default!;
    [Parameter] public EventCallback<AppSettings> SettingsChanged { get; set; } = default!;

    private record ThemeOption(string Value, string Text);
    private IEnumerable<ThemeOption> Themes { get; set; } = [];

    protected override void OnInitialized()
        => Themes = [.. ThemeHelper.GetThemes(webHostEnvironment.WebRootFileProvider)
                                   .Select(a => new ThemeOption(a, ThemeHelper.GetDisplayName(a)))];
}
