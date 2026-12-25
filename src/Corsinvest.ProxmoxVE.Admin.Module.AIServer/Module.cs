/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Corsinvest.ProxmoxVE.Admin.Core.Security;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Identity;
using Corsinvest.ProxmoxVE.Admin.Module.AIServer.Helpers;
using Corsinvest.ProxmoxVE.Admin.Module.AIServer.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Corsinvest.ProxmoxVE.Admin.Module.AIServer;

public class Module : ModuleBase
{
    public const string AppTokenName = "AI Server";
    public const string RoleName = "AI Server Tools";

    // Every permission a tool asks for: those of the role, with what an edition adds to it, and the two the role leaves out
    public IEnumerable<Permission> ToolPermissions
        => Roles.SelectMany(a => a.Permissions)
                .Concat(ExtraPermissions)
                .DistinctBy(a => a.Key);

    protected override IEnumerable<Permission> ExtraPermissions => [Permissions.Tools.DownloadIso, Permissions.Tools.DeleteIso, Permissions.Tools.GetNodeSyslog];
    private const string HeaderApiKey = "X-API-Key";

    public Module()
    {
        Keywords = "mcp,protocol,ai,integration,api,claude,assistant,tools,llm,context";
        ModuleType = ModuleType.Application;
        Name = "AI Server";
        Description = "Model Context Protocol server for AI integration with Proxmox VE";
        Category = Categories.Utilities;
        Scope = ClusterScope.All;
        Slug = "ai-server";
        HelpUrl = "modules/ai-server";

        NavBar = [
            new(this,"Overview",string.Empty)
            {
                Render = new(typeof(Components.Overview)),
                Icon = PveAdminUIHelper.Icons.Overview
            },
            new(this,"API Access")
            {
                Render = new(typeof(Components.ApiAccess)),
                Icon = PveAdminUIHelper.Icons.Status
            },
            new(this,"Bridge")
            {
                Render = new(typeof(Components.Bridge)),
                Icon = "cable"
            },
            new(this,"Activity")
            {
                Render = new(typeof(Core.Components.SubscriptionRequired)),
                Icon = PveAdminUIHelper.Icons.History
            }
        ];

        Link = new(this, Name, string.Empty)
        {
            Icon = "hub",
            Render = NavBar.ToList()[0].Render
        };

        Widgets =
        [
            .. ModuleWidget.EnterprisePlaceholder(this, "Status", "MCP server status, last call and failed authentications", 3, 5, false),
            .. ModuleWidget.EnterprisePlaceholder(this, "Errors", "Failed and denied tool calls (last 24 hours)", 3, 5, false),
            .. ModuleWidget.EnterprisePlaceholder(this, "Daily Calls", "Successful/Failed tool calls per day (last 30 days)", 6, 5, false),
            .. ModuleWidget.EnterprisePlaceholder(this, "Top Tools", "Most called tools with their errors (last 30 days)", 4, 5, false),
            .. ModuleWidget.EnterprisePlaceholder(this, "Duration", "Average and maximum duration per tool (last 30 days)", 4, 5, false),
            .. ModuleWidget.EnterprisePlaceholder(this, "Tokens", "Tool calls per token (last 30 days)", 4, 5, false)
        ];

        Roles =
        [
            new(RoleName,
                "AI Server Tools",
                false,
                true,
                [// VM tools
                 Permissions.Tools.ListVms,
                 Permissions.Tools.ListSnapshots,
                 Permissions.Tools.GetVmConfig,
                 Permissions.Tools.ChangeVmState,
                 Permissions.Tools.CreateVmSnapshot,
                 Permissions.Tools.DeleteVmSnapshot,
                 Permissions.Tools.RollbackVmSnapshot,
                 Permissions.Tools.MigrateVm,
                 Permissions.Tools.BackupVm,
                 Permissions.Tools.ListVmRrdData,
                 // Node tools
                 Permissions.Tools.ListNodes,
                 Permissions.Tools.GetNodeStatus,
                 Permissions.Tools.ListReplications,
                 Permissions.Tools.ListNodeRrdData,
                 Permissions.Tools.ListTasks,
                 Permissions.Tools.GetTaskLog,
                 Permissions.Tools.GetClusterLog,
                 // Storage tools
                 Permissions.Tools.ListStorage,
                 Permissions.Tools.ListPools,
                 Permissions.Tools.ListBackups,
                 Permissions.Tools.ListStorageContent,
                 Permissions.Tools.ListBackupJobs,
                 Permissions.Tools.DeleteBackup,
                 Permissions.Tools.DeleteStorageContent,
                 Permissions.Tools.ListIsos,
                 Permissions.Tools.ListTemplates,
                 // Cluster tools
                 Permissions.Tools.GetClusterStatus,
                 Permissions.Tools.GetClusterOptions])
        ];
    }

    protected override string PermissionBaseKey => Permissions.BaseName;

    protected override void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        AddSettings<Settings, Components.RenderSettings>(services);
        services.AddScoped<IAiServerService, AiServerService>();

        IEnumerable<Type> tools = [.. GetTools()];
        services.AddMcpServer()
                .WithHttpTransport()
                .WithRequestFilters(a =>
                {
                    a.AddCallToolFilter(ActivityHelper.AuditToolCall);
                    a.AddCallToolFilter(ReadOnlyHelper.Guard(tools));
                })
                .WithTools(tools);
    }

    public override Task FixAsync(IServiceScope scope) => RunAsync(scope);

    protected override async Task RunAsync(IServiceScope scope)
    {
        // Create default app token with role
        var appTokenService = scope.GetRequiredService<IAppTokenService>();
        var token = await appTokenService.GetByName(AppTokenName);
        if (token is null)
        {
            (_, token) = await appTokenService.GenerateAsync(AppTokenName, null, null);
        }

        await appTokenService.SyncRolesAsync(token.Id, [RoleName, ClusterPermissions.RoleAdmin.Key]);
    }

    protected virtual IEnumerable<Type> GetTools()
        => [typeof(Tools.ClusterTools),
            typeof(Tools.NodeTools),
            typeof(Tools.StorageTools),
            typeof(Tools.VmTools)];

    protected override void Map(WebApplication app) =>
        app.MapMcp("/mcp")
           .AddEndpointFilter(async (context, next) =>
           {
               var httpContext = context.HttpContext;
               using var scope = httpContext.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateScope();
               var settingsService = scope.GetRequiredService<ISettingsService>();
               var logger = httpContext.RequestServices.GetRequiredService<ILogger<Module>>();

               // Get settings
               var settings = settingsService.GetForModule<Module, Settings>(ApplicationHelper.AllClusterName);
               if (!settings.Enabled)
               {
                   httpContext.Response.StatusCode = 503;
                   await httpContext.Response.WriteAsJsonAsync(new { error = "MCP Server is disabled" });
                   return Results.Empty;
               }

               if (!httpContext.Request.Headers.TryGetValue(HeaderApiKey, out var apiKey))
               {
                   httpContext.Response.StatusCode = 401;
                   await httpContext.Response.WriteAsJsonAsync(new { error = $"'{HeaderApiKey}' API Key required" });
                   return Results.Empty;
               }

               var auditService = scope.GetRequiredService<IAuditService>();
               var appTokenService = scope.GetRequiredService<IAppTokenService>();
               var validation = await appTokenService.ValidateAsync(apiKey!);
               if (!validation.IsValid)
               {
                   // Only the failures are counted: past the limit no audit row and no notification
                   var requestLimiter = httpContext.RequestServices.GetRequiredService<RequestLimiter>();
                   var address = httpContext.Connection.RemoteIpAddress + string.Empty;
                   if (!requestLimiter.TryAcquireAttempt("mcp", address))
                   {
                       httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                       httpContext.Response.Headers.RetryAfter = "60";
                       await httpContext.Response.WriteAsJsonAsync(new { error = "Too many failed attempts" });
                       return Results.Empty;
                   }

                   var tokenFingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey!)))[..12];
                   await auditService.LogAsync(ActivityHelper.AuthAction,
                                               false,
                                               $"{validation.Describe()} (fingerprint: {tokenFingerprint})");

                   await scope.GetEventNotificationService().PublishAsync(new McpAuthFailedNotification());
                   httpContext.Response.StatusCode = 401;
                   await httpContext.Response.WriteAsJsonAsync(new { error = "Invalid or expired token" });
                   return Results.Empty;
               }

               var token = validation.Token!;
               httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
                   new Claim(ApplicationClaimTypes.AppTokenId, token.Id.ToString()),
                   new Claim(ClaimTypes.Name, token.Name)
               ], "AppToken"));

#if DEBUG
               httpContext.Request.EnableBuffering();
               using (var reader = new StreamReader(httpContext.Request.Body,
                                                   Encoding.UTF8,
                                                   detectEncodingFromByteOrderMarks: false,
                                                   leaveOpen: true))
               {
                   var body = await reader.ReadToEndAsync();
                   httpContext.Request.Body.Position = 0;
                   Debug.WriteLine("=============================");
                   Debug.WriteLine(body);
               }
#endif

               return await next(context);
           });
}
