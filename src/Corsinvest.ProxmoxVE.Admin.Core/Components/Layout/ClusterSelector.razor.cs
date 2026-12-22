/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.Layout;

public partial class ClusterSelector(ISettingsService settingsService) : IClusterName
{
    private string _clusterName = default!;
    [Parameter]
    public string ClusterName
    {
        get => _clusterName;
        set
        {
            _clusterName = value;
            RefreshData();
        }
    }

    [Parameter] public EventCallback<string> ClusterNameChanged { get; set; } = default!;

    private string? Icon { get; set; }
    private string? DisplayName { get; set; }
    private string? FullDisplayName { get; set; }
    private string SearchString { get; set; } = default!;
    private RadzenTextBox SearchBoxRef { get; set; } = default!;

    private List<ClusterSettings> Clusters { get; set; } = [];
    private bool HasClusters => Clusters.Count != 0;

    private IEnumerable<ClusterSettings> Data
        => Clusters.Where(a => a.FullDisplayName.Contains(SearchString, StringComparison.OrdinalIgnoreCase), !string.IsNullOrWhiteSpace(SearchString));

    protected override async Task OnParametersSetAsync()
    {
        var clusters = new List<ClusterSettings>();
        foreach (var item in settingsService.GetEnabledClustersSettings())
        {
            if (await HasPermissionAsync(item.Name, ClusterPermissions.Cluster.SelectCluster)) { clusters.Add(item); }
        }
        Clusters = clusters;
    }

    private void RefreshData()
    {
        var clusterSettings = settingsService.GetClusterSettings(ClusterName);
        DisplayName = clusterSettings?.DisplayName ?? L["Select Cluster..."];
        FullDisplayName = clusterSettings?.FullDisplayName;
        Icon = clusterSettings?.TypeIcon;
    }

    private async Task OnMenuClick(RadzenProfileMenuItem item)
    {
        if (item.Value is string clusterName)
        {
            ClusterName = clusterName;
            if (ClusterNameChanged.HasDelegate) { await ClusterNameChanged.InvokeAsync(clusterName); }
        }
    }
}
