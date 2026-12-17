/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components.DataGrid;
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Services;
using Corsinvest.ProxmoxVE.Diagnostic.Api;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Components;

public partial class Detail(IDbContextFactory<ModuleDbContext> dbContextFactory,
                            NotificationService notificationService,
                            IDiagnosticService diagnosticService,
                            IModuleService moduleService)
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;
    [Parameter] public int ResultId { get; set; } = default!;

    private Module Module => moduleService.Get<Module>()!;

    private RadzenDataGrid<JobDetail> DataGridRef { get; set; } = default!;
    private IEnumerable<JobDetail> Items { get; set; } = [];
    private IEnumerable<JobDetail> ResolvedItems { get; set; } = [];

    // An ignored issue hides the finding to every user: only for who can read the whole cluster
    private bool ClusterRead { get; set; }

    private string GetHelpUrl(JobDetail item) => diagnosticService.GetHelpUrl(item);
    private string? GetPveUrl(JobDetail item)
        => diagnosticService.GetPveResourceUrl(item.IdResource, item.Context, ClusterName);

    protected override async Task OnInitializedAsync()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();

        ClusterRead = await PermissionService.HasClusterReadAsync(ClusterName);
        Items = await Helpers.DiagnosticPermissions.FilterAsync(PermissionService,
                                                                ClusterName,
                                                                await db.JobDetails.Where(a => a.JobResult.Id == ResultId && !a.IsIgnoredIssue).ToListAsync(),
                                                                a => a.IdResource,
                                                                a => a.Context);

        if (await db.JobResults.FindAsync(ResultId) is { } result)
        {
            ResolvedItems = await Helpers.DiagnosticPermissions.FilterAsync(PermissionService,
                                                                            ClusterName,
                                                                            await ChangeHelper.GetResolvedAsync(db, result),
                                                                            a => a.IdResource,
                                                                            a => a.Context);
        }
    }

    private static BadgeStyle GetChangeStyle(IssueChange change)
        => change switch
        {
            IssueChange.New => BadgeStyle.Danger,
            IssueChange.Worsened => BadgeStyle.Warning,
            IssueChange.Improved => BadgeStyle.Success,
            _ => BadgeStyle.Light
        };

    //private static string GetColor(Group group)
    //{
    //    var color = group.Data.Key switch
    //    {
    //        DiagnosticResultGravity.Info => Colors.InfoLighter,
    //        DiagnosticResultGravity.Warning => Colors.WarningLighter,
    //        DiagnosticResultGravity.Critical => Colors.DangerLighter,
    //        _ => Colors.Info,
    //    };

    //    return color;
    //}

    //private static void RowRender(RowRenderEventArgs<JobDetail> args)
    //{
    //    var color = args.Data.Gravity switch
    //    {
    //        DiagnosticResultGravity.Info => Colors.InfoLighter,
    //        DiagnosticResultGravity.Warning => Colors.WarningLighter,
    //        DiagnosticResultGravity.Critical => Colors.DangerLighter,
    //        _ => Colors.Info,
    //    };
    //    args.Attributes.Add("style", $"background-color: {color}; color: {Colors.Black}:");
    //}

    private void OnRender(DataGridRenderEventArgs<JobDetail> args)
    {
        if (args.FirstRender)
        {
            args.Grid!.Groups.Add(new()
            {
                Title = L["Gravity"],
                Property = nameof(JobDetail.Gravity),
                SortOrder = SortOrder.Descending
            });

            StateHasChanged();
        }
    }

    private GroupCollapseState Groups { get; } = new();

    private void OnGroupRowRender(GroupRowRenderEventArgs args)
    {
        Groups.OnRender(args);

        // The gravity groups are collapsed, so their header is all the reader sees of a hundred
        // findings: colouring it says how bad the report is before anything is expanded. Only the
        // header row — colouring every finding underneath would leave nothing legible.
        if (args.Group?.Data.Key is DiagnosticResultGravity gravity)
        {
            args.Attributes["class"] = $"cv4pve-diag-group {GravityCssClass(gravity)}";
        }
    }

    /// <summary>Theme variables rather than fixed colours: the grid is also rendered on a dark
    /// background, where a hard-coded pastel is unreadable.</summary>
    private static string GravityCssClass(DiagnosticResultGravity gravity) => gravity switch
    {
        DiagnosticResultGravity.Critical => "critical",
        DiagnosticResultGravity.Warning => "warning",
        DiagnosticResultGravity.Info => "info",
        _ => "ok",
    };

    private async Task IgnoreIssueAsync(JobDetail item)
    {
        if (!await HasPermissionAsync(ClusterName, Module.Permissions.IgnoredIssue.Data.Create) || !ClusterRead) { return; }

        await using var db = await dbContextFactory.CreateDbContextAsync();

        if (await db.IgnoredIssues.FromClusterName(ClusterName)
                                  .Where(a => a.IdResource == item.IdResource
                                                && a.ErrorCode == item.ErrorCode
                                                && a.Context == item.Context
                                                && a.Description == item.Description
                                                && a.SubContext == item.SubContext
                                                && a.Gravity == item.Gravity)
                                  .AnyAsync())
        {
            notificationService.Warning(L["Issue already exists!"]);
        }
        else
        {
            await db.IgnoredIssues.AddAsync(new()
            {
                ClusterName = ClusterName,
                IdResource = item.IdResource,
                ErrorCode = item.ErrorCode,
                Context = item.Context,
                Description = item.Description,
                SubContext = item.SubContext,
                Gravity = item.Gravity
            });
            await db.SaveChangesAsync();

            notificationService.Success(L["Issue created!"]);
        }
    }
}
