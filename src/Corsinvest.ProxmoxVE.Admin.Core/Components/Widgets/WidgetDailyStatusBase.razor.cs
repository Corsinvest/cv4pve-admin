/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Components.Widgets;

public abstract partial class WidgetDailyStatusBase<TNotification>(EventNotificationService eventNotificationService)
    : IModuleWidget<object>, IDisposable
    where TNotification : IEventNotification
{
    protected virtual int DaysRange => 14;
    protected virtual string EmptyText => L["No runs in the last {0} days.", DaysRange];

    public record StatusEntry(DateTime Start, bool Status);
    public record DayPoint(string DayLabel, int Success, int Failed);

    [Parameter] public object Settings { get; set; } = default!;
    [Parameter] public EventCallback<object> SettingsChanged { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = [];
    [Parameter] public bool InEditing { get; set; }

    protected List<DayPoint> Points { get; set; } = [];
    protected bool Loading { get; set; } = true;
    private bool _disposed;
    private int _renderKey;
    private int _lastRenderedKey;

    protected abstract Task<List<StatusEntry>> LoadEntriesAsync(DateTime cutoff);

    protected override bool ShouldRender()
    {
        if (_renderKey == _lastRenderedKey) { return false; }
        _lastRenderedKey = _renderKey;
        return true;
    }

    protected override async Task OnInitializedAsync()
    {
        eventNotificationService.Subscribe<TNotification>(HandleDataChangedNotificationAsync);
        await RefreshDataAsync();
    }

    private async Task HandleDataChangedNotificationAsync(TNotification _)
        => await InvokeAsync(async () =>
        {
            await RefreshDataAsync();
            StateHasChanged();
        });

    public async Task RefreshDataAsync()
    {
        if (_disposed) { return; }
        Loading = true;
        try
        {
            // Today and the days before it, each with its bar even when nothing ran
            var cutoff = DateTime.UtcNow.Date.AddDays(-(DaysRange - 1));
            var entries = (await LoadEntriesAsync(cutoff)).ToLookup(e => e.Start.Date);

            Points = [.. Enumerable.Range(0, DaysRange)
                .Select(i => cutoff.AddDays(i))
                .Select(day => new DayPoint(
                    DayLabel: day.ToString("MM-dd"),
                    Success: entries[day].Count(e => e.Status),
                    Failed: entries[day].Count(e => !e.Status)))];
            _renderKey++;
        }
        finally
        {
            Loading = false;
            _renderKey++;
        }

        if (!_disposed) { await InvokeAsync(StateHasChanged); }
    }

    public void Dispose()
    {
        _disposed = true;
        eventNotificationService.Unsubscribe<TNotification>(HandleDataChangedNotificationAsync);
        GC.SuppressFinalize(this);
    }
}
