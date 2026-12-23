/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Web;
using Corsinvest.ProxmoxVE.Admin.Core.Components.Widgets;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.Components.Widgets;

public partial class ClustersStatus(IAdminService adminService, ISettingsService settingsService)
    : WidgetThumbDetailsBase<object>(adminService, settingsService)
{
    protected override async Task RefreshDataAsyncInt()
    {
        var clusterClients = new List<ClusterClient>();
        foreach (var clusterClient in AdminService.GetFrom(ClusterNames.Where(a => a != ApplicationHelper.AllClusterName)))
        {
            if (await PermissionService.HasClusterReadAsync(clusterClient.Settings.Name)) { clusterClients.Add(clusterClient); }
        }

        var results = await Task.WhenAll(clusterClients.Select(CheckAsync));
        var settingsUrl = $"{UrlHelper.SystemUrl}/{HttpUtility.UrlEncode("Proxmox VE Clusters").ToLowerInvariant()}";

        Items = [.. results.Where(a => a.Error != null)
                           .Select(a => new Data($"{a.Name}: {a.Error}", 1, settingsUrl))];
        Count = Items.Count();
        Status = clusterClients.Count == 0
                    ? WidgetState.NotConfigured
                    : Count > 0 ? WidgetState.Issues : WidgetState.Ok;
        Message = clusterClients.Count == 0
                    ? L["No cluster configured"]
                    : L["{0} of {1} clusters connected", clusterClients.Count - Count, clusterClients.Count];
    }

    private static async Task<(string Name, string? Error)> CheckAsync(ClusterClient clusterClient)
    {
        try
        {
            await clusterClient.CachedData.GetResourcesAsync(false);
            return (clusterClient.Settings.Name, null);
        }
        catch (Exception ex)
        {
            return (clusterClient.Settings.Name, ex.Message);
        }
    }
}
