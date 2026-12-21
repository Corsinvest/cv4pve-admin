/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Common;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Vm;
using Mapster;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Common;

public partial class ResourcesView(IAdminService adminService) : IRefreshableData,
                                                                 IClusterNamesParameters,
                                                                 IDisposable
{
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? AdditionalAttributes { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = [];
    [Parameter] public EventCallback<IEnumerable<string>> ClusterNamesChanged { get; set; } = default!;
    [Parameter] public string? Style { get; set; }
    [Parameter] public bool UseProgressBarPercentage { get; set; } = true;
    [Parameter] public bool DescriptionAsLink { get; set; } = true;
    [Parameter] public DataGridSettings DataGridSettings { get; set; } = new();
    [Parameter] public EventCallback<DataGridSettings> DataGridSettingsChanged { get; set; } = default!;
    [Parameter] public Func<ClusterResourceItem, string, bool>? FilterExpression { get; set; }
    [Parameter] public Func<ClusterResourceItem, string, bool>? SelectedItemExpression { get; set; }
    [Parameter] public bool ShowSnapshotSize { get; set; }
    [Parameter] public bool ShowOsInfo { get; set; }
    [Parameter] public RenderFragment<ClusterResourceItem> Template { get; set; } = default!;
    [Parameter] public bool ShowLoading { get; set; }
    [Parameter] public bool AvailableCommands { get; set; }
    [Parameter] public ResourcesViewPropertyIconStatus PropertyIconStatus { get; set; } = ResourcesViewPropertyIconStatus.None;
    [Parameter] public ResourceColumnIconStatus IconStatus { get; set; } = ResourceColumnIconStatus.IconAndText;
    [Parameter] public ClusterResourceType ResourceType { get; set; } = ClusterResourceType.All;
    [Parameter] public RenderFragment? TemplateToolbar { get; set; }
    [Parameter] public DataGridSelectionMode SelectionMode { get; set; } = DataGridSelectionMode.Single;
    [Parameter] public IList<ClusterResourceItem> SelectedItems { get; set; } = [];
    [Parameter] public EventCallback<IList<ClusterResourceItem>> SelectedItemsChanged { get; set; }
    [Parameter] public HashSet<string> PickableColumns { get; set; } = [];
    [Parameter] public bool AllowColumnPicking { get; set; } = true;
    [Parameter] public bool ShowSearchBox { get; set; } = true;
    [Parameter] public EventCallback OnDataLoaded { get; set; }
    [Parameter] public ResourcesViewType ViewType { get; set; } = ResourcesViewType.List;
    [Parameter] public EventCallback<ResourcesViewType> ViewTypeChanged { get; set; }
    [Parameter] public bool ShowViewTypeSelector { get; set; }

    // File name of the Excel export, without extension. Empty, as in the pickers and the widgets, hides the button.
    [Parameter] public string? ExportName { get; set; }

    private EventCallback<MouseEventArgs> ExportCallback
        => string.IsNullOrEmpty(ExportName)
            ? default
            : EventCallback.Factory.Create<MouseEventArgs>(this, () => DataGridRef!.ExportToExcelAllAsync(ExportName));

    private int _refreshInterval;
    [Parameter]
    public int RefreshInterval
    {
        get => _refreshInterval;
        set
        {
            if (_refreshInterval != value)
            {
                _refreshInterval = value;
                StartTimer();
            }
        }
    }

    private RadzenDataGrid<ClusterResourceItem>? DataGridRef { get; set; }
    private SearchTextBox<ClusterResourceItem>? SearchTextBox { get; set; }
    private ResourceCards? ResourceCards { get; set; }

    private IEnumerable<ClusterResourceItem> SearchFilteredItems
        => _searchFilters.Any()
            ? [.. Items.AsQueryable().Where(_searchFilters.ToList(), LogicalFilterOperator.Or, FilterCaseSensitivity.CaseInsensitive)]
            : Items;

    private void UpdateCardFilters()
    {
        if (IsLoading || ViewType != ResourcesViewType.Card) { return; }

        CardFilters = [ .. (DataGridRef?.ColumnsCollection ?? [])
                                    .Where(c => c.Filterable && c.FilterPropertyType != null && c.GetFilterValue() != null)
                                    .Select(c => new FilterDescriptor
                                    {
                                        Property = c.Property,
                                        FilterProperty = c.FilterProperty,
                                        FilterValue = c.GetFilterValue(),
                                        FilterOperator = c.GetFilterOperator(),
                                        SecondFilterValue = c.GetSecondFilterValue(),
                                        SecondFilterOperator = c.GetSecondFilterOperator(),
                                        LogicalFilterOperator = LogicalFilterOperator.And,
                                        CollectionFilterMode = c.GetCollectionFilterMode(),
                                        Type = c.FilterPropertyType
                                    }),
                        .. _searchFilters];
    }

    private List<ClusterResourceItem> Items { get; set; } = [];
    private Dictionary<string, string> TagStyleColorMaps { get; set; } = [];
    private Dictionary<string, ResourceCardInfo> CardInfos { get; set; } = [];

    private bool IsLoading { get; set; }
    private bool IsCalculateSnapshotSize { get; set; }
    private bool IsGetOsInfo { get; set; }
    private bool AllowCalculateSnapshotSize { get; set; }
    private string CommandsWidth { get; set; } = "100px";
    private bool HasColumnForVm => ResourceType.HasFlag(ClusterResourceType.Vm) || ResourceType.HasFlag(ClusterResourceType.All);
    private bool HasColumnForNode => ResourceType.HasFlag(ClusterResourceType.Node) || ResourceType.HasFlag(ClusterResourceType.All);
    private bool HasColumnForStorage => ResourceType.HasFlag(ClusterResourceType.Storage) || ResourceType.HasFlag(ClusterResourceType.All);
    private IEnumerable<FilterDescriptor> CardFilters { get; set; } = [];

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private bool _disposed;
    private bool _inGetGroupHeader;
    private Timer? _timer;
    private IEnumerable<FilterDescriptor> _searchFilters = [];

    protected override void OnParametersSet() => StartTimer();
    protected override Task OnInitializedAsync() => RefreshDataAsync();

    private async Task OnSearchFiltersChanged(IEnumerable<FilterDescriptor> filters)
    {
        _searchFilters = filters;
        UpdateCardFilters();
        await InvokeAsync(StateHasChanged);
    }

    private async Task SetViewTypeAsync(ResourcesViewType viewType)
    {
        ViewType = viewType;
        await ViewTypeChanged.InvokeAsync(ViewType);
        await ClearSearchAsync();
        if (ViewType == ResourcesViewType.Card) { await RefreshDataAsync(); }
    }

    private async Task ClearSearchAsync()
    {
        _searchFilters = [];
        if (SearchTextBox != null) { await SearchTextBox.ClearAsync(); }
        if (ResourceCards != null) { await ResourceCards.ClearSearchAsync(); }
    }

    public async Task RefreshDataAsync()
    {
        if (_disposed || !await _refreshLock.WaitAsync(0)) { return; }
        IsLoading = true;

        try
        {
            await RefreshDataAsyncInt();
        }
        finally
        {
            IsLoading = false;
            if (!_disposed) { _refreshLock?.Release(); }
        }
    }

    private async Task RefreshDataAsyncInt()
    {
        var clusterClients = adminService.GetFrom(ClusterNames);
        var clusterNames = clusterClients.Select(a => a.Settings.Name).ToHashSet();
        Items.RemoveAll(a => !clusterNames.Contains(a.ClusterName));

        foreach (var clusterClient in clusterClients)
        {
            var clusterName = clusterClient.Settings.Name;
            PveClient? client = null;

            try
            {
                client = await clusterClient.GetPveClientAsync();
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Failed to connect to cluster {ClusterName}", clusterName);
            }

            if (client == null) { continue; }

            TagStyleColorMaps[clusterName] = await clusterClient.CachedData.GetTagStyleColorMapAsync(false);

            var resources = await clusterClient.CachedData.GetResourcesAsync(false);
            var items = resources
                                .AsQueryable()
                                .ProjectToType<ClusterResourceItem>()
                                .ToList()
                                .Select(item =>
                                {
                                    item.ClusterName = clusterName;
                                    item.LinkPve = UrlHelper.GetPveUrl(client.BaseAddress, item.Id);
                                    item.Link = UrlHelper.Resources.GetUrl(item, clusterName);
                                    return item;
                                })
                                .Where(a => FilterExpression!(a, clusterName), FilterExpression != null)
                                .ToList();

            //remove items that the user has not permission to see
            var allowedItems = new List<ClusterResourceItem>();
            foreach (var item in items)
            {
                if (await PermissionService.HasAsync(clusterName, item))
                {
                    allowedItems.Add(item);
                }
            }
            items = allowedItems;

            #region Sync data
            var existingItemsDict = Items.ToDictionary(a => (a.Id, a.ClusterName));

            // Add or update items
            foreach (var item in items)
            {
                if (existingItemsDict.TryGetValue((item.Id, item.ClusterName), out var row))
                {
                    item.Adapt(row);
                }
                else
                {
                    Items.Add(item);
                }
            }

            // Remove old items
            var newItemsKeys = items.Select(a => (a.Id, a.ClusterName)).ToHashSet();
            foreach (var item in Items.Where(a => a.ClusterName == clusterName
                                                    && !newItemsKeys.Contains((a.Id, a.ClusterName))).ToList())
            {
                Items.Remove(item);
            }
            #endregion

            if (ViewType == ResourcesViewType.Card)
            {
                await InvokeAsync(StateHasChanged);
                await UpdateCardInfosAsync(clusterName, clusterClient.CachedData, client, resources, items);
            }

            if (ShowOsInfo)
            {
                IsGetOsInfo = true;
                foreach (var item in Items.Where(a => a.ResourceType == ClusterResourceType.Vm))
                {
                    item.Set(await clusterClient.CachedData.GetVmOsInfoAsync(item.Node, item.VmType, item.VmId, item.IsRunning, false));
                    await InvokeAsync(StateHasChanged);
                }
                IsGetOsInfo = false;
            }

            #region Snapshot
            if (clusterClient.Settings.AllowCalculateSnapshotSize && ShowSnapshotSize) { AllowCalculateSnapshotSize = true; }

            if (AllowCalculateSnapshotSize)
            {
                IsCalculateSnapshotSize = true;
                await InvokeAsync(StateHasChanged);

                var disks = await clusterClient.CachedData.GetStorageSnapshotInfosAsync(false);

                foreach (var item in Items)
                {
                    item.SnapshotsSize = item.ResourceType switch
                    {
                        ClusterResourceType.Node => StorageSnapshotHelper.CalculateSnapshots(item.Node, disks, false),
                        ClusterResourceType.Vm => StorageSnapshotHelper.CalculateSnapshots(item.Node, item.VmId, disks, false),
                        ClusterResourceType.Storage => StorageSnapshotHelper.CalculateSnapshots(item.Node, item.Storage, disks, false),
                        ClusterResourceType.Unknown or ClusterResourceType.Pool or ClusterResourceType.Sdn or ClusterResourceType.All => 0,
                        _ => 0
                    };

                    item.SnapshotsReplicationSize = item.ResourceType switch
                    {
                        ClusterResourceType.Node => StorageSnapshotHelper.CalculateSnapshots(item.Node, disks, true),
                        ClusterResourceType.Vm => StorageSnapshotHelper.CalculateSnapshots(item.Node, item.VmId, disks, true),
                        ClusterResourceType.Storage => StorageSnapshotHelper.CalculateSnapshots(item.Node, item.Storage, disks, true),
                        ClusterResourceType.Unknown or ClusterResourceType.Pool or ClusterResourceType.Sdn or ClusterResourceType.All => 0,
                        _ => 0
                    };
                }

                IsCalculateSnapshotSize = false;
            }
            #endregion
        }

        Items = [.. Items];

        if (SelectedItemExpression != null)
        {
            SelectedItems = [.. Items.Where(a => SelectedItemExpression(a, a.ClusterName))];
            await SelectedItemsChanged.InvokeAsync(SelectedItems);
        }

        UpdateCardFilters();
        await InvokeAsync(StateHasChanged);
        if (OnDataLoaded.HasDelegate) { await InvokeAsync(OnDataLoaded.InvokeAsync); }
    }

    private async Task UpdateCardInfosAsync(string clusterName,
                                            ClusterCachedData cachedData,
                                            PveClient client,
                                            IEnumerable<ClusterResource> resources,
                                            IEnumerable<ClusterResourceItem> items)
    {
        var guests = resources.Where(a => a.ResourceType == ClusterResourceType.Vm && !a.IsTemplate).ToList();

        foreach (var item in items.Where(a => a.ResourceType is ClusterResourceType.Node or ClusterResourceType.Vm))
        {
            var key = ResourceCardInfo.GetKey(item);
            if (!CardInfos.TryGetValue(key, out var cardInfo))
            {
                cardInfo = new ResourceCardInfo();
                CardInfos[key] = cardInfo;
            }

            if (item.ResourceType == ClusterResourceType.Node ? !item.IsOnline : !item.IsRunning)
            {
                cardInfo.History.Clear();
                cardInfo.Seeded = false;
            }
        }

        // RRD of the last hour, once per card, so the trend shows at once and not after two refreshes
        using var semaphore = new SemaphoreSlim(5);
        await Task.WhenAll(items.Where(a => a.ResourceType is ClusterResourceType.Node or ClusterResourceType.Vm
                                            && (a.ResourceType == ClusterResourceType.Node ? a.IsOnline : a.IsRunning)
                                            && CardInfos.TryGetValue(ResourceCardInfo.GetKey(a), out var info)
                                            && !info.Seeded)
                                .Select(async item =>
        {
            await semaphore.WaitAsync();
            try
            {
                var points = item.ResourceType == ClusterResourceType.Node
                                ? (await cachedData.GetRrdDataAsync(item.Node, RrdDataTimeFrame.Hour, RrdDataConsolidation.Average, false))
                                    .Select(a => (a.CpuUsagePercentage, a.MemoryUsagePercentage))
                                : (await cachedData.GetRrdDataAsync(item.Node, item.VmType, item.VmId, RrdDataTimeFrame.Hour, RrdDataConsolidation.Average, false))
                                    .Select(a => (a.CpuUsagePercentage, a.MemoryUsagePercentage));

                CardInfos[ResourceCardInfo.GetKey(item)].Seed(points.Where(a => !double.IsNaN(a.Item1) && !double.IsNaN(a.Item2)));
            }
            catch (Exception ex)
            {
                CardInfos[ResourceCardInfo.GetKey(item)].Seeded = true;
                Logger.LogDebug(ex, "Failed to read RRD data of {Id} in cluster {ClusterName}", item.Id, clusterName);
            }
            finally
            {
                semaphore.Release();
            }
        }));

        foreach (var guest in items.Where(a => a.ResourceType == ClusterResourceType.Vm && a.IsRunning))
        {
            CardInfos[ResourceCardInfo.GetKey(guest)].AddPoint(guest.CpuUsagePercentage, guest.MemoryUsagePercentage);
        }

        await Task.WhenAll(items.Where(a => a.ResourceType == ClusterResourceType.Node).Select(async node =>
        {
            var info = CardInfos[ResourceCardInfo.GetKey(node)];

            var nodeGuests = guests.Where(a => a.Node == node.Node).ToList();
            info.VmTotal = nodeGuests.Count(a => a.VmType == VmType.Qemu);
            info.VmRunning = nodeGuests.Count(a => a.VmType == VmType.Qemu && a.IsRunning);
            info.CtTotal = nodeGuests.Count(a => a.VmType == VmType.Lxc);
            info.CtRunning = nodeGuests.Count(a => a.VmType == VmType.Lxc && a.IsRunning);

            if (!node.IsOnline)
            {
                info.LoadAverage = null;
                info.IoDelay = null;
                return;
            }

            info.AddPoint(node.CpuUsagePercentage, node.MemoryUsagePercentage);

            try
            {
                var status = await client.Nodes[node.Node].Status.GetAsync();
                info.LoadAverage = status.LoadAvg?.FirstOrDefault();
                info.IoDelay = Math.Round(status.Wait * 100, 1);
                info.PveVersion = status.PveVersion?.Split('/').ElementAtOrDefault(1) ?? status.PveVersion;
            }
            catch (Exception ex)
            {
                Logger.LogDebug(ex, "Failed to read status of node {Node} in cluster {ClusterName}", node.Node, clusterName);
            }
        }));
    }

    public Task ReloadSettingsAsync() => DataGridRef!.ReloadSettings(true);
    public void SaveSettings() => DataGridRef?.SaveSettings();

    private bool IsPickable(string propertyName) => PickableColumns.Count == 0 || PickableColumns.Contains(propertyName);

    private ResourceColumnIconStatus GetIconStatus(string propertyName)
        => (PropertyIconStatus, propertyName) switch
        {
            (ResourcesViewPropertyIconStatus.Type, nameof(ClusterResource.Type)) => IconStatus,
            (ResourcesViewPropertyIconStatus.Status, nameof(ClusterResource.Status)) => IconStatus,
            (ResourcesViewPropertyIconStatus.Description, nameof(ClusterResource.Description)) => IconStatus,
            (ResourcesViewPropertyIconStatus.VmId, nameof(ClusterResource.VmId)) => IconStatus,
            (ResourcesViewPropertyIconStatus.Node, nameof(ClusterResource.Node)) => IconStatus,
            (ResourcesViewPropertyIconStatus.Storage, nameof(ClusterResource.Storage)) => IconStatus,
            _ => ResourceColumnIconStatus.None
        };

    private string GetGroupHeader(Group group)
    {
        if (_inGetGroupHeader) { return string.Empty; }
        _inGetGroupHeader = true;

        var sb = new List<string>();

        void GetUsages(IEnumerable<ClusterResource> items)
            => sb.AddRange(items.GetResourceUsage(L).Select(a => $"<strong>{a.Name}</strong>: {a.Usage}%"));

        if (group.Data.Count > 0)
        {
            var firstItem = group.Data.FlattenItems<ClusterResourceItem>().FirstOrDefault();
            if (firstItem is not null)
            {
                var clusterName = firstItem.ClusterName;

                if (group.GroupDescriptor!.Property == nameof(IClusterName.ClusterName))
                {
                    GetUsages(Items.Where(a => a.ClusterName == clusterName));
                }
                else if (group.GroupDescriptor.Property == nameof(INode.Node))
                {
                    GetUsages(Items.Where(a => a.ClusterName == clusterName && a.Node == group.Data.Key));
                }
            }
        }

        _inGetGroupHeader = false;
        return sb.JoinAsString(" ");
    }

    private void StartTimer()
    {
        StopTimer();

        if (RefreshInterval > 0)
        {
            _timer = new Timer(async _ =>
            {
                try
                {
                    await RefreshDataAsync();
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Failed to refresh resources");
                }
            }, null, RefreshInterval * 1000, RefreshInterval * 1000);
        }
    }

    private void StopTimer()
    {
        _timer?.Change(Timeout.Infinite, 0);
        _timer?.Dispose();
        _timer = null;
    }

    public IReadOnlyList<ClusterResourceItem> GetItems() => Items;
    public Task ExpandRowsAsync(IEnumerable<ClusterResourceItem> items) => DataGridRef!.ExpandRows(items);

    private async Task OnDataGridSettingsChanged()
    {
        UpdateCardFilters();
        await DataGridSettingsChanged.InvokeAsync(DataGridSettings);
        await InvokeAsync(StateHasChanged);
    }

    public void Dispose()
    {
        _disposed = true;
        StopTimer();
        _refreshLock?.Dispose();
        GC.SuppressFinalize(this);
    }
}
