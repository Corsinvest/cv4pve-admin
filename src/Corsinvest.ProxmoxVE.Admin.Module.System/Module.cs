/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Persistence;
using Corsinvest.ProxmoxVE.Admin.Module.System.BackgroundJobs;
using Corsinvest.ProxmoxVE.Admin.Module.System.HealthMonitoring;
using Corsinvest.ProxmoxVE.Admin.Module.System.ReleaseChecker;
using Corsinvest.ProxmoxVE.Admin.Module.System.Security;
using Corsinvest.ProxmoxVE.Admin.Module.System.Settings;
using Corsinvest.ProxmoxVE.Admin.Module.System.TaskTracking;
using Corsinvest.ProxmoxVE.Admin.Module.System.TaskTracking.Components;
using Corsinvest.ProxmoxVE.Admin.Module.System.TaskTracking.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace Corsinvest.ProxmoxVE.Admin.Module.System;

public class Module : ModuleBase
{
    protected ModuleLinkBase PveClusterLink { get; }
    protected ModuleLinkBase TasksLink { get; }

    public Module()
    {
        Keywords = "system,admin,configuration,security,users,monitoring,settings,clusters";
        ModuleType = ModuleType.Application;
        Name = "Admin Area";
        Description = "System administration, security, monitoring and Proxmox VE cluster configuration";
        Slug = "system";
        HelpUrl = "configuration/admin-area";
        Icon = "build";
        Scope = ClusterScope.All;
        LinkPosition = ModuleLinkPosition.ProfileMenu;

        PveClusterLink = new ModuleLinkBase(this, "Proxmox VE Clusters")
        {
            Icon = PveAdminUIHelper.Icons.Cluster,
            Render = new(typeof(Components.ClusterConfig.RenderClustersSettings))
        };

        TasksLink = new ModuleLinkBase(this, "Tasks")
        {
            Render = new(typeof(Tasks)),
            Icon = "task"
        };

        var baseUrl = GetBaseUrl(ApplicationHelper.AllClusterName);
        UrlHelper.NewPveConfigUrl = $"{baseUrl}/{PveClusterLink.Url}?{nameof(Components.ClusterConfig.RenderClustersSettings.Create)}=true";
        UrlHelper.NewPveConfigPermission = PveClusterLink.Permission;
        UrlHelper.SystemTasksUrl = $"{baseUrl}/{TasksLink.Url}";
        UrlHelper.SystemUrl = baseUrl;

        CreateNavMenu();

        Link = new(this, Name, string.Empty)
        {
            Render = NavBar.ToList()[0].Render,
            Icon = "build"
        };

        Widgets =
        [
            new(this, "Clusters Status")
            {
                Description = "Connection to each Proxmox VE cluster",
                RenderInfo = new(typeof(Components.Widgets.ClustersStatus)),
                Width = 6,
                Height = 4
            },
            new(this, "Failed Jobs")
            {
                Description = "Background jobs that ended with an error",
                RenderInfo = new(typeof(Components.Widgets.FailedJobs)),
                Width = 6,
                Height = 4,
            },
            .. ModuleWidget.EnterprisePlaceholder(this, "Failed Sign-ins", "Failed sign-ins in the last 24 hours and their addresses", 6, 4, false),
            .. ModuleWidget.EnterprisePlaceholder(this, "Users", "Active, locked and unconfirmed users", 6, 4, false),
        ];

        Roles = [new(Security.Permissions.Users.Data.Permissions
                             .CombineWith(Security.Permissions.Users.ResetPassword)
                             .CombineWith(Security.Permissions.Users.DisableTwoFactor)
                             .CombineWith(Security.Permissions.Users.Permissions)
                             .CombineWith(Security.Permissions.Roles.Data)
                             .CombineWith(Security.Permissions.Roles.Permissions)
                             .CombineWith(Security.Permissions.AppTokens.Data)
                             .CombineWith(Security.Permissions.AppTokens.Permissions)
                             .CombineWith(BackgroundJobs.Permissions.Dashboard)
                             .CombineWith(Core.TaskTracking.Permissions.Read)
                             .CombineWith(Core.TaskTracking.Permissions.Stop)
                             .CombineWith(Core.Security.Auth.SessionPermissions.Manage))];
    }

    protected override string PermissionBaseKey { get; } = "System";

    protected virtual void CreateNavMenu() => NavBar =
        [
            new(this,"Overview", string.Empty)
            {
                Render = new(typeof(Components.Overview)),
                Icon = PveAdminUIHelper.Icons.Overview
            },

            PveClusterLink,

            new(this, "Security")
            {
                Icon = PveAdminUIHelper.Icons.Security,
                Child =
                [
                    new(this,"Users","security/users")
                    {
                        Render = new(typeof(Core.Components.SubscriptionRequired)),
                        Icon = PveAdminUIHelper.Icons.Users
                    },
                    new(this,"Roles")
                    {
                        Render = new(typeof(Core.Components.SubscriptionRequired)),
                        Icon = PveAdminUIHelper.Icons.Roles
                    },
                    new(this,"App Tokens")
                    {
                        Render = new(typeof(Core.Components.SubscriptionRequired)),
                        Icon = "vpn_key"
                    },
                    new(this,"Audit Logs")
                    {
                        Render = new(typeof(Core.Components.SubscriptionRequired)),
                        Icon = PveAdminUIHelper.Icons.AuditLogs
                    },
                    new(this,"External Authentication")
                    {
                        Render = new(typeof(Core.Components.SubscriptionRequired)),
                        Icon = "key"
                    },
                    new(this,"Active Sessions")
                    {
                        Render = new (typeof(Core.Components.ActiveSessions)),
                        Icon = PveAdminUIHelper.Icons.Sessions
                    },
                ]
            },

            new(this,"Monitoring")
            {
                Icon = "monitoring",
                Child =
                [
                    new(this,"System information")
                    {
                        Render = new (typeof(Components.Monitoring.SystemInfo)),
                        Icon = "info"
                    },

                    new (this, "Background Jobs")
                    {
                        Render = new (typeof(BackgroundJobs.Components.Dashboard)),
                        Icon = "schedule"
                    },

                    TasksLink,

                    new(this,"Logs")
                    {
                        Render = new (typeof(Core.Components.SubscriptionRequired)),
                        Icon = "description"
                    }
                ]
            },

            new(this, "Maintenance")
            {
                Icon = "build_circle",
                Render = new(typeof(Components.Maintenance))
            },

            new(this,"Settings")
            {
                Icon = "settings",
                Child =
                [
                    new(this,"General")
                    {
                        Icon = "settings_applications",
                        Render = SettingsHelper.CreateSettingsAccordion([GetSectionSMTPConfiguration(),
                                                                         GetSectionTaskCleanup()])
                    },
                    .. GetAppearanceLinks()
                ]
            },

            new(this,"Notifications")
            {
                Render = new (typeof(Components.NotifierSettings)),
                Icon = PveAdminUIHelper.Icons.Notifications
            },

            new(this,"Support")
            {
                Render = new (typeof(Components.Support)),
                Icon = "support_agent"
            },

            new(this,"Enterprise Modules")
            {
                Render = new (typeof(Components.EnterpriseModules)),
                Icon = "diamond"
            },
        ];

    //protected static RenderComponentInfo CreateSettingsAccordion(IEnumerable<Core.Components.Settings.SettingSection<AppSettings>> sections)
    //    => new(typeof(Core.Components.Settings.SettingsAccordion<AppSettings>),
    //           new Dictionary<string, object> { [nameof(Core.Components.Settings.SettingsAccordion<>.Sections)] = sections });

    protected static Core.Components.Settings.SettingSection<AppSettings> GetSectionTaskCleanup()
        => new()
        {
            Title = "Task Cleanup",
            Description = "Configure automatic cleanup of completed task history",
            Icon = "auto_delete",
            ComponentType = typeof(TaskTracking.Components.TaskCleanupConfig),
            OnSavedAsync = (scope, _) => { scope.InitializeTaskCleanupJob(); return Task.CompletedTask; }
        };

    private IEnumerable<ModuleLinkBase> GetAppearanceLinks()
        => ThemeHelper.AllowSelection
            ? [new ModuleLinkBase(this, "Appearance")
               {
                   Icon = "palette",
                   Render = SettingsHelper.CreateSettingsAccordion(GetSectionsTheme())
               }]
            : [];

    protected static IEnumerable<Core.Components.Settings.SettingSection<AppSettings>> GetSectionsTheme()
        => ThemeHelper.AllowSelection ? [GetSectionTheme()] : [];

    protected static Core.Components.Settings.SettingSection<AppSettings> GetSectionTheme()
        => new()
        {
            Title = "Theme",
            Description = "Default theme for all users, each user can choose another one in the profile",
            Icon = "contrast",
            ComponentType = typeof(Components.ThemeSettings),
            GetRedirectUrl = (_, currentUrl) => currentUrl
        };

    protected static Core.Components.Settings.SettingSection<AppSettings> GetSectionSMTPConfiguration()
        => new()
        {
            Title = "SMTP Configuration",
            Description = "Configure SMTP server settings for email notifications",
            Icon = PveAdminUIHelper.Icons.Email,
            ComponentType = typeof(Components.SmtpConfig)
        };

    protected override void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddDbContextFactoryPostgreSql<ModuleDbContext>("system")
                   .AddHealthChecksAdmin()
                   .AddSettingsAdmin()
                   .AddSecurityAdmin(configuration)
                   .AddBackgroundJobsAdmin(configuration)
                   .AddReleaseServices()
                   .AddTaskTracker();

    // Non-generic PostgreSqlModuleMaintenance because the System ModuleDbContext inherits
    // from IdentityDbContext, not ModuleDbContextBase<T>.
    public override IModuleMaintenance GetMaintenance(IServiceScope scope)
        => new PostgreSqlModuleMaintenance(scope.GetRequiredService<ModuleDbContext>());

    // Running tasks are stale only when the server starts: a CLI command runs next to a live server,
    // and Maintenance "Fix All" runs inside it
    public override Task FixAsync(IServiceScope scope) => SetupAsync(scope, false);

    protected override Task RunAsync(IServiceScope scope)
        => SetupAsync(scope, !scope.GetRequiredService<ApplicationStateService>().IsCliCommand);

    private static async Task SetupAsync(IServiceScope scope, bool abandonStaleTasks)
    {
        await scope.MigrateDbAsync<ModuleDbContext>();
        scope.SetBackgroundJobsDashboardTitle();
        await scope.InitializeSecurityAsync();
        if (abandonStaleTasks) { await scope.AbandonStaleTasksAsync(); }
        scope.InitializeTaskCleanupJob();
    }

    protected override void Map(WebApplication app)
    {
        app.MapHealthChecksAdmin();
        app.MapSecurityAdmin();
        app.MapBackgroundJobsAdmin();
    }
}
