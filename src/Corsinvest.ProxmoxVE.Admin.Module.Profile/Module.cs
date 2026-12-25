/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Configuration;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Admin.Core.Models;
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;
using Corsinvest.ProxmoxVE.Admin.Module.Profile.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Corsinvest.ProxmoxVE.Admin.Module.Profile;

public class Module : ModuleBase
{
    public Module()
    {
        Keywords = "profile,account,password,2fa,authentication,sessions,user,security";
        ModuleType = ModuleType.Application;
        Name = "Profile";
        Description = "User profile, password and security settings";
        Slug = "profile";
        HelpUrl = "configuration/profile";
        Icon = "account_circle";
        LinkPosition = ModuleLinkPosition.ProfileMenu;
        Scope = ClusterScope.All;

        var passwordLink = new ModuleLinkBase(this, "Password")
        {
            Render = new(typeof(Components.ChangePassword)),
            Icon = "lock"
        };

        UrlHelper.ChangePasswordUrl = $"{GetBaseUrl(ApplicationHelper.AllClusterName)}/{passwordLink.Url}";

        NavBar =
        [
            new(this,"Overview", string.Empty)
            {
                Render = new(typeof(Components.Overview)),
                Icon = PveAdminUIHelper.Icons.Overview
            },
            new(this,"Preferences", "preferences")
            {
                Icon = "tune",
                Render = SettingsHelper.CreateSettingsAccordion<UserSettings>([new()
                {
                    Title = "Language",
                    Description = "Select your preferred language for the user interface",
                    Icon = "translate",
                    ComponentType = typeof(Components.CulturePreferences),
                    GetRedirectUrl = GetSetCultureUrl
                },
                .. GetSectionsTheme()],true),
            },

            //new(this,"Profile")
            //{
            ////                Render = typeof(Components.AppSettings),
            //},
            //new(this,"Account")
            //{
            //    Render = new(typeof(Components.Account)),
            //},
            passwordLink,
            new(this,"Two-factor authentication (2FA)","2fa")
            {
                Render = new(GetTwoFactorAuthenticationType()),
                Icon = "security"
            },
            //new(this,"Passkeys","passkeys")
            //{
            //    Render = new(GetPasskeysAuthenticationType())
            //},
            //new(this,"Access tokens")
            //{
            //    //Render = typeof(Components.AppSettings),
            //},
            //new(this,"Preferences")
            //{
            //    //Render = typeof(Components.NotificationsSettings),
            //},
            new(this,"Audit Logs")
            {
                Render = new(GetAuditLogsType()),
                Icon = PveAdminUIHelper.Icons.AuditLogs
            },
            new(this,"Active Sessions")
            {
                Render = new(typeof(Components.ActiveSessions)),
                Icon = PveAdminUIHelper.Icons.Sessions
            }
        ];

        Widgets =
        [
            .. ModuleWidget.EnterpriseUserPlaceholder(this, "Activity", "Your actions per day in the last 12 months", 16, 4),
            .. ModuleWidget.EnterpriseUserPlaceholder(this, "Two-factor Authentication", "Whether two-factor authentication protects your account", 8, 4),
            new(this, "Sessions")
            {
                Description = "Your open sessions with browser, system, address and last activity",
                RenderInfo = new(typeof(Components.Widgets.Sessions)),
                Width = 12,
                Height = 5,
                ShowInDashboard = false
            },
            .. ModuleWidget.EnterpriseUserPlaceholder(this, "Recent Sign-ins", "Your last sign-ins with date, address and method", 12, 5),
        ];

        Link = new(this, Name, string.Empty)
        {
            Render = NavBar.ToList()[0].Render,
            Icon = "account_circle"
        };

        Roles =
        [
            new Role(PermissionBaseKey,
                     "Profile User",
                     true,
                     true,
                     NavBarPermissions)
        ];
    }

    private static IEnumerable<Core.Components.Settings.SettingSection<UserSettings>> GetSectionsTheme()
        => ThemeHelper.AllowSelection
            ? [new()
               {
                   Title = "Theme",
                   Description = "Select the theme of the user interface",
                   Icon = "palette",
                   ComponentType = typeof(Components.ThemePreferences),
                   GetRedirectUrl = (_, currentUrl) => currentUrl
               }]
            : [];

    private static string GetSetCultureUrl(UserSettings settings, string currentUrl)
        => $"/set-culture?culture={Uri.EscapeDataString(settings.Culture)}&redirectUri={Uri.EscapeDataString(currentUrl)}";

    protected override string PermissionBaseKey { get; } = "Profile";

    protected override void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddDetection();
        services.AddSingleton<CircuitHandler, SessionInfoCircuitHandler>();
        services.AddSingleton<ISessionsInfoTracker>(sp => (SessionInfoCircuitHandler)sp.GetRequiredService<CircuitHandler>());
    }

    protected override void Map(WebApplication app)
    {
        app.UseDetection();

        app.MapGet("/set-culture", (string culture, string redirectUri, HttpContext context) =>
        {
            if (ApplicationHelper.SupportedCultures.Contains(culture)) { context.Response.AppendCultureCookie(culture); }
            return Results.LocalRedirect(UrlHelper.SanitizeReturnUrl(redirectUri));
        }).RequireAuthorization();
    }

    protected virtual Type GetTwoFactorAuthenticationType() => typeof(Core.Components.SubscriptionRequired);
    protected virtual Type GetPasskeysAuthenticationType() => typeof(Core.Components.SubscriptionRequired);
    protected virtual Type GetAuditLogsType() => typeof(Core.Components.SubscriptionRequired);
}
