/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth.AppTokens;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth.Permissions;
using Corsinvest.ProxmoxVE.Admin.Module.System.Security.Components;
using Corsinvest.ProxmoxVE.Admin.Module.System.Security.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.Security;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSecurityAdmin(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IAccountEmailSender, EmailSenderService>();
        services.AddScoped<IEmailSender<ApplicationUser>>(a => a.GetRequiredService<IAccountEmailSender>());
        services.AddScoped<IAppTokenService, AppTokenService>();

        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();
        services.AddSingleton<DbTicketStore>();
        services.AddSingleton<ITicketStore>(a => a.GetRequiredService<DbTicketStore>());
        services.AddSingleton<ISessionStore>(a => a.GetRequiredService<DbTicketStore>());
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.AddAuthentication(options =>
        {
            options.DefaultScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
        })
        .AddIdentityCookies();
        //.AddScheme<AppTokenAuthenticationOptions, AppTokenAuthenticationHandler>(
        //    AppTokenAuthenticationHandler.SchemeName, _ => { });

        var cookieLifetime = TimeSpan.FromDays(configuration.GetValue("CookieSettings:ExpireDays", 14));

        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme,
                                                        options => options.ExpireTimeSpan = cookieLifetime);

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Login";
            options.LogoutPath = "/Logout";
            options.AccessDeniedPath = "/AccessDenied";

            // Cookie security settings
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = cookieLifetime;
        });

        // The store of the application: the one that closes the sessions of a user must be the same.
        // Read when the options are built, not injected: the store itself reads these options
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
                .Configure<IServiceProvider>((options, sp) => options.SessionStore = sp.GetRequiredService<ITicketStore>());

        services.AddAuthorization();

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedEmail = true;
            options.SignIn.RequireConfirmedAccount = true;

            //read from settings
            var sectionPasswordOptions = configuration.GetSection("Security:PasswordOptions");
            if (sectionPasswordOptions.Exists())
            {
                var passwordOptions = sectionPasswordOptions.Get<PasswordOptions>()!;
                options.Password.RequiredLength = passwordOptions.RequiredLength;
                options.Password.RequireNonAlphanumeric = passwordOptions.RequireNonAlphanumeric;
                options.Password.RequireDigit = passwordOptions.RequireDigit;
                options.Password.RequireLowercase = passwordOptions.RequireLowercase;
                options.Password.RequireUppercase = passwordOptions.RequireUppercase;
            }

            var sectionLockoutOptions = configuration.GetSection("Security:LockoutOptions");
            if (sectionLockoutOptions.Exists())
            {
                var lockoutOptions = sectionLockoutOptions.Get<LockoutOptions>()!;
                options.Lockout.MaxFailedAccessAttempts = lockoutOptions.MaxFailedAccessAttempts;
                options.Lockout.AllowedForNewUsers = lockoutOptions.AllowedForNewUsers;
                options.Lockout.DefaultLockoutTimeSpan = lockoutOptions.DefaultLockoutTimeSpan == TimeSpan.Zero
                                                            ? TimeSpan.FromMinutes(15)
                                                            : lockoutOptions.DefaultLockoutTimeSpan;
            }

            // 2FA settings
            options.Tokens.AuthenticatorTokenProvider = TokenOptions.DefaultAuthenticatorProvider;
        })
        .AddRoles<ApplicationRole>()
        .AddEntityFrameworkStores<ModuleDbContext>()
        .AddSignInManager()
        .AddClaimsPrincipalFactory<ApplicationClaimsPrincipalFactory>()
        .AddDefaultTokenProviders();

        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IAuditService, AuditService>();
        services.TryAddScoped<IExternalAuthenticationService, NullExternalAuthenticationService>();
        services.AddScoped<IPermissionsSummaryDialogService, PermissionsSummaryDialogService>();

        return services;
    }

    public static Task InitializeSecurityAsync(this IServiceScope scope)
        => PopulateSecurityAsync(scope.ServiceProvider);

    public static void MapSecurityAdmin(this WebApplication app) => app.MapAdditionalIdentityEndpoints();

    private static async Task PopulateSecurityAsync(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Module));
        logger.LogDebug("Initialize Security db");

        await ApplyBackwardCompatFixesAsync(services, logger);

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var adminUser = await userManager.FindByEmailAsync(ApplicationHelper.DefaultAdminUsername);
        if (adminUser == null)
        {
            adminUser = new ApplicationUser
            {
                UserName = ApplicationHelper.DefaultAdminUsername,
                IsActive = true,
                DisplayName = "Admin",
                Email = ApplicationHelper.DefaultAdminUsername,
                EmailConfirmed = true,
                BuiltIn = true
            };

            //default password
            await userManager.CreateAsync(adminUser, ApplicationHelper.DefaultUserPassword);
        }

        var systemUser = await userManager.FindByNameAsync(SystemUser.UserName);
        if (systemUser == null)
        {
            // Renamed by the user editor, which used to rewrite the user name from the email
            systemUser = await userManager.FindByEmailAsync(SystemUser.Email);
            if (systemUser != null)
            {
                var renamed = await userManager.SetUserNameAsync(systemUser, SystemUser.UserName);
                if (renamed.Succeeded)
                {
                    logger.LogInformation("System account renamed back to '{UserName}'", SystemUser.UserName);
                }
                else
                {
                    logger.LogError("System account could not be renamed back to '{UserName}': {Error}", SystemUser.UserName, renamed);
                }
            }
        }

        if (systemUser == null)
        {
            systemUser = new ApplicationUser
            {
                UserName = SystemUser.UserName,
                IsActive = true,
                DisplayName = SystemUser.DisplayName,
                Email = SystemUser.Email,
                EmailConfirmed = false,
                BuiltIn = true,
                LockoutEnabled = true,
                LockoutEnd = DateTimeOffset.MaxValue,
            };

            //no password: cannot log in
            var created = await userManager.CreateAsync(systemUser);
            if (!created.Succeeded)
            {
                logger.LogError("System account could not be created: {Error}. Scheduled jobs will run without a valid user.", created);
            }
        }
        SystemUser.Id = systemUser.Id;

        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
        var permissionService = services.GetRequiredService<IPermissionService>();

        await AddSystemRolesAsync(userManager, roleManager, permissionService, services, adminUser);
        await AddSystemRolesAsync(userManager, roleManager, permissionService, services, systemUser);
    }

    private static async Task AddSystemRolesAsync(UserManager<ApplicationUser> userManager,
                                                  RoleManager<ApplicationRole> roleManager,
                                                  IPermissionService permissionService,
                                                  IServiceProvider services,
                                                  ApplicationUser user)
    {
        await roleManager.CreateAsync(RoleConstants.AdministratorRole, "Admin", true, false);
        await userManager.AddToRolesAsync(user, [RoleConstants.AdministratorRole]);

        var roles = new[]
        {
            ClusterPermissions.RoleAdmin,
            ClusterPermissions.RoleNodeUser,
            ClusterPermissions.RoleStorageUser,
            ClusterPermissions.RoleVmUser,
            ApplicationPermissions.Role
        };
        foreach (var item in roles)
        {
            var role = await roleManager.CreateAsync(item, permissionService);
            await userManager.AddToRoleAsync(user, role.Name!);

            if (ClusterPermissions.RoleAdmin == item)
            {
                await permissionService.AddForRoleAsync(role.Id,
                                                        item.Permissions.Select(a => new PermissionData(ApplicationHelper.AllClusterName, a.Key, "*", true, true)));
            }
        }

        //create roles for module
        foreach (var module in services.GetRequiredService<IModuleService>().Modules)
        {
            await userManager.AddToRoleAsync(user, (await roleManager.CreateAsync(module.RoleAdmin, permissionService)).Name!);

            //role and permission specific module
            foreach (var item in module.AllRoles)
            {
                await roleManager.CreateAsync(item, permissionService);
            }
        }
    }

    /// <summary>
    /// Run all idempotent backward-compat data fixes for older installations.
    /// Add new sub-fixes here when historical bugs leave stale rows that need
    /// realignment at boot. Each sub-fix must be safe to run on already-fixed
    /// or fresh databases (no-op when nothing matches).
    /// </summary>
    private static async Task ApplyBackwardCompatFixesAsync(IServiceProvider services, ILogger logger)
    {
        await using var db = await services.GetRequiredService<IDbContextFactory<ModuleDbContext>>().CreateDbContextAsync();

        // Builtin role permissions with Path="*" were seeded with
        // Propagated=false, which broke checks against specific paths (e.g.
        // /vms/1000). New rows are now written with Propagated=true.
        var propagatedRows = await db.RolePermissions
                                     .Where(r => r.BuiltIn && r.Path == "*" && !r.Propagated)
                                     .ExecuteUpdateAsync(s => s.SetProperty(r => r.Propagated, true));
        if (propagatedRows > 0)
        {
            logger.LogInformation("Realigned {Rows} builtin role permission(s) to Propagated=true", propagatedRows);
        }

        // System Report: a report cannot be edited, the Edit permission it used to create commanded nothing
        const string removedReportEdit = "SystemReport.Report.Data.Edit";
        var removedRows = await db.RolePermissions.Where(a => a.PermissionKey == removedReportEdit).ExecuteDeleteAsync()
                          + await db.UserPermissions.Where(a => a.PermissionKey == removedReportEdit).ExecuteDeleteAsync();
        if (removedRows > 0)
        {
            logger.LogInformation("Removed {Rows} assignment(s) of the unused permission {Key}", removedRows, removedReportEdit);
        }
    }
}
