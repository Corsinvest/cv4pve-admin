/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Configuration;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Admin.Core.Services;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Corsinvest.ProxmoxVE.Admin.Components;

public partial class App(ThemeService themeService,
                         NavigationManager navigationManager,
                         ISettingsService settingsService,
                         IWebHostEnvironment webHostEnvironment,
                         IOptions<CookieThemeServiceOptions> cookieThemeOptions)
{
    [CascadingParameter] private HttpContext HttpContext { get; set; } = default!;

    private string ThemeName { get; set; } = ThemeHelper.DefaultTheme;

    //private static IComponentRenderMode InteractiveServerWithoutPrerendering = new InteractiveServerRenderMode(prerender: false);

    //private IComponentRenderMode? RenderModeForPage
    //    => HttpContext.Request.Path.StartsWithSegments("/Account")
    //        ? null
    //        : RenderMode.InteractiveServer;

    private IComponentRenderMode? PageRenderMode
        => HttpContext.AcceptsInteractiveRouting() ? new InteractiveServerRenderMode(prerender: false) : null;

    protected override void OnInitialized()
    {
        base.OnInitialized();

        if (HttpContext != null)
        {
            ThemeName = ThemeHelper.Resolve(webHostEnvironment.WebRootFileProvider,
                                            settingsService.Get<UserSettings>(true).Theme,
                                            settingsService.Get<AppSettings>().Theme);

            var cookieTheme = HttpContext.Request.Cookies[ApplicationHelper.CookieThemeName];
            var theme = ThemeHelper.GetTheme(ThemeName, ThemeHelper.IsDark(cookieTheme));
            themeService.SetTheme(theme, false);

            // The interactive circuit restores the theme from the cookie: keep it on the theme chosen in the settings
            if (cookieTheme != theme && !HttpContext.Response.HasStarted)
            {
                HttpContext.Response.Cookies.Append(ApplicationHelper.CookieThemeName,
                                                    theme,
                                                    new()
                                                    {
                                                        Path = "/",
                                                        Expires = DateTimeOffset.UtcNow.Add(cookieThemeOptions.Value.Duration),
                                                        Secure = cookieThemeOptions.Value.IsSecure
                                                    });
            }
        }
    }
}
