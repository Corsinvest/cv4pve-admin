/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Services;
using Corsinvest.ProxmoxVE.Admin.Module.Bots.Telegram;

namespace Corsinvest.ProxmoxVE.Admin.Module.Bots.Components.Widgets;

public partial class BotStatus(IAdminService adminService,
                               ISettingsService settingsService,
                               IEnumerable<IHostedService> hostedServices)
{
    [Parameter] public object Settings { get; set; } = default!;
    [Parameter] public EventCallback<object> SettingsChanged { get; set; }
    [Parameter] public IEnumerable<string> ClusterNames { get; set; } = [];
    [Parameter] public bool InEditing { get; set; }

    private record Item(string ClusterName, BotgramService.BotInfo Info, int AllowedChats, string Url);

    private List<Item> Items { get; set; } = [];

    protected override Task OnInitializedAsync() => RefreshDataAsync();

    public Task RefreshDataAsync()
    {
        var botgramService = hostedServices.OfType<BotgramService>().First();
        var clusterNames = ClusterNames.Any() ? ClusterNames : adminService.Select(a => a.Settings.Name);

        Items = [.. clusterNames.Select(a => (ClusterName: a, Settings: settingsService.GetForModule<Module, Settings>(a)))
                                .Where(a => a.Settings.Enabled && a.Settings.Telegram.Enabled)
                                .Select(a => new Item(a.ClusterName,
                                                      botgramService.GetInfo(a.ClusterName),
                                                      a.Settings.Telegram.GetChatsId().Length,
                                                      $"{UrlHelper.ModuleUrl("bots", a.ClusterName)}/telegram"))];
        return Task.CompletedTask;
    }
}
