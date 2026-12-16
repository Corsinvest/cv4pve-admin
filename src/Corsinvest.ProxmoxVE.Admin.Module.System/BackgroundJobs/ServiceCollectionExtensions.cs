/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Module.System.BackgroundJobs.Filters;
using Corsinvest.ProxmoxVE.Admin.Module.System.BackgroundJobs.Services;
using Hangfire;
using Hangfire.Console.Extensions;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.BackgroundJobs;

internal static class ServiceCollectionExtensions
{
    public static string BackgroundJobsDashboardUrl { get; } = "/background-jobs-internal";

    //internal static Permission DashboardPermission { get; } = new(Permissions.BaseName, "Dashboard", "Show dashboard Hangfire");

    //protected override string PermissionBaseKey => Permissions.BaseName;

    public static IServiceCollection AddBackgroundJobsAdmin(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTransient<IBackgroundJobService, BackgroundJobService>();

        services.AddHangfireConsoleExtensions();

        GlobalJobFilters.Filters.Add(new AutomaticRetryAttribute { Attempts = 0 });
        //GlobalJobFilters.Filters.Add(new DisableConcurrentExecutionAttribute(60) { });
        GlobalJobFilters.Filters.Add(new PreventConcurrentExecutionWithJobAndArgsFilter());

        //services.AddSingleton<JobActivator, JobActivatorEx>();
        services.AddHangfire((sp, config) =>
        {
            config.UsePostgreSqlStorage(options => options.UseNpgsqlConnection(configuration.GetConnectionString("DefaultConnection")),
                                                                               new PostgreSqlStorageOptions { SchemaName = "hangfire" });

            AddJobFilters(sp);
            // config.UseFilter(new SkipConcurrentExecutionFilter(provider.GetRequiredService<ILogger<SkipConcurrentExecutionFilter>>()));
            config.UseColouredConsoleLogProvider();
            config.UseRecommendedSerializerSettings();
            config.UseSerilogLogProvider();
        });

        services.AddHangfireServer();

        return services;
    }

    // The title is read per request: it is set from the settings once the database is migrated,
    // because on a new database the settings table does not exist yet when the routes are mapped
    private static readonly DashboardOptions _dashboardOptions = new()
    {
        DarkModeEnabled = true,
        AppPath = null,
        DashboardTitle = $"{new AppSettings().AppName} Jobs",
        DisplayStorageConnectionString = false,
        Authorization = [new HangfireDashboardAuthorizationFilter()]
    };

    public static void SetBackgroundJobsDashboardTitle(this IServiceScope scope)
        => _dashboardOptions.DashboardTitle = $"{scope.GetSettingsService().GetAppSettings().AppName} Jobs";

    // Called from the AddHangfire lambda and from the fallback in MapBackgroundJobsAdmin, whichever runs first:
    // a second call adds nothing, otherwise every filter would run twice for each job.
    // UserContextJobFilter must run before LogJobFilter so the log entries see the principal populated by the former.
    private static readonly Lock _filtersLock = new();

    private static void AddJobFilters(IServiceProvider serviceProvider)
    {
        lock (_filtersLock)
        {
            if (GlobalJobFilters.Filters.Select(a => a.Instance).OfType<UserContextJobFilter>().Any()) { return; }

            GlobalJobFilters.Filters.Add(new UserContextJobFilter(serviceProvider));
            GlobalJobFilters.Filters.Add(new LogJobFilter(serviceProvider));
            GlobalJobFilters.Filters.Add(new PingJobFilter(serviceProvider));
        }
    }

    public static void MapBackgroundJobsAdmin(this WebApplication app)
    {
        // Fallback: if AddHangfire lambda was bypassed (e.g. Elsa starts its
        // own Hangfire server before our config runs), our filters never get
        // registered. Add them here against the live application provider.
        AddJobFilters(app.Services);

        app.MapHangfireDashboard(BackgroundJobsDashboardUrl, _dashboardOptions);
    }
}
