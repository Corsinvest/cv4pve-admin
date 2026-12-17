/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Net.Mime;
using Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Services;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Components;

public partial class Scans(IBrowserService browserService,
                             IDbContextFactory<ModuleDbContext> dbContextFactory,
                             IBackgroundJobService backgroundJobService,
                             ISettingsService settingsService,
                             DialogService dialogService,
                             NotificationService notificationService,
                             IDiagnosticService diagnosticService,
                             EventNotificationService eventNotificationService) : IClusterName,
                                                                                  IRefreshableData,
                                                                                  IDisposable
{
    [CascadingParameter(Name = nameof(ClusterName))] public string ClusterName { get; set; } = default!;
    [SupplyParameterFromQuery] public int? Id { get; set; }

    private Settings Settings { get; set; } = new();
    private IList<Data> SelectedItems { get; set; } = [];
    private bool InDownload { get; set; }
    private RadzenDataGrid<Data> DataGridRef { get; set; } = default!;
    private ResultLoadData<Data> ResultLoadData { get; set; } = new(null!, -1, null);

    private bool _expanded;
    private GridLoader<JobResult, Data>? _loader;

    private record Data(int Id,
                         int Warning,
                         int Critical,
                         int Info,
                         DateTime Start,
                         DateTime? End)
    {
        public TimeSpan Duration
            => End.HasValue
                ? (End - Start).Value
                : TimeSpan.Zero;
    }

    protected override async Task OnInitializedAsync()
    {
        eventNotificationService.Subscribe<DataChangedNotification>(HandleDataChangedNotificationAsync);
        await RefreshDataAsync();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            _loader = GridLoader.Create<JobResult, Data>(DataGridRef, defaultOrderBy: "Start desc, Id desc");
        }
    }

    private async Task HandleDataChangedNotificationAsync(DataChangedNotification notification)
    {
        await InvokeAsync(async () =>
        {
            await RefreshDataAsync();
            StateHasChanged();
        });
    }

    private async Task LoadDataAsync(LoadDataArgs args)
    {
        if (_loader is null) { return; }
        await using var db = await dbContextFactory.CreateDbContextAsync();
        ResultLoadData = await _loader.LoadAsync(db.JobResults
                                                   .FromClusterName(ClusterName)
                                                   .Where(a => a.Id == Id, !_expanded && Id != null),
                                                 args,
                                                 a => new Data(a.Id,
                                                               a.Warning,
                                                               a.Critical,
                                                               a.Info,
                                                               a.Start,
                                                               a.End));
    }

    private async Task OnGridRenderAsync(DataGridRenderEventArgs<Data> _)
    {
        if (!_expanded && Id != null && ResultLoadData.Data is { Count: > 0 })
        {
            _expanded = true;
            var item = ResultLoadData.Data.FirstOrDefault(a => a.Id == Id);
            if (item != null) { await DataGridRef.ExpandRow(item); }
        }
    }

    // The counts, the report, a scan and deleting it are about the whole cluster
    private bool ClusterRead { get; set; }

    public async Task RefreshDataAsync()
    {
        ClusterRead = await PermissionService.HasClusterReadAsync(ClusterName);
        Settings = settingsService.GetForModule<Module, Settings>(ClusterName);
        if (_loader is not null) { await _loader.RefreshAsync(); }
        else if (DataGridRef != null) { await InvokeAsync(DataGridRef.Reload); }
    }

    private async Task DeleteAsync()
    {
        if (!await HasPermissionAsync(ClusterName, Module.Permissions.Scan.Delete)) { return; }
        if (!ClusterRead)
        {
            notificationService.Warning(L["Deleting a scan requires the Read permission on the whole cluster"]);
            return;
        }

        if (await dialogService.ConfirmAsync(L["Are you sure?"], L["Delete selected row"], true))
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            await db.JobResults.DeleteAsync(SelectedItems[0].Id);
            await eventNotificationService.PublishAsync(new DataChangedNotification());
            //await DataGridRef.Reload();
            notificationService.Info(L["Row has been deleted!"]);
        }
    }

    private Task KeyDownAsync(KeyboardEventArgs e) => e.HandleGridKeysAsync(SelectedItems.Any(), DeleteAsync);

    private async Task DownloadAsync(RadzenSplitButtonItem? item)
    {
        if (!await HasPermissionAsync(ClusterName, Module.Permissions.Scan.Data.Export) || !ClusterRead) { return; }

        var format = item?.Value switch
        {
            nameof(ReportFormat.Excel) => ReportFormat.Excel,
            _ => ReportFormat.Pdf,
        };

        InDownload = true;

        await using var db = await dbContextFactory.CreateDbContextAsync();
        var result = (await db.JobResults
                               .Include(a => a.Details)
                                .ThenInclude(a => a.Compliances)
                               .FromIdAsync(SelectedItems[0].Id))!;
        result.ResolvedDetails = await ChangeHelper.GetResolvedAsync(db, result);
        await using var ms = diagnosticService.GenerateReport(result, format);

        var (extension, contentType) = format switch
        {
            ReportFormat.Pdf => ("pdf", MediaTypeNames.Application.Pdf),
            ReportFormat.Excel => ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };

        await browserService.DownloadFileAsync($"Diagnostic-{result.ClusterName}-{result.Start:yyyyMMddHHmmss}.{extension}", ms, contentType);

        InDownload = false;
    }

    private async Task ScanAsync()
    {
        if (!await HasPermissionAsync(ClusterName, Module.Permissions.Scan.Run) || !ClusterRead) { return; }

        backgroundJobService.Enqueue<Job>(a => a.ScanAsync(ClusterName));
        notificationService.Info(L["Scan started!"]);
    }

    public void Dispose()
    {
        eventNotificationService.Unsubscribe<DataChangedNotification>(HandleDataChangedNotificationAsync);
        _loader?.Dispose();
    }
}
