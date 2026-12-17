/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Components.Widgets;
using Corsinvest.ProxmoxVE.Admin.Core.Services;
using Corsinvest.ProxmoxVE.Admin.Module.Bots.Telegram;

namespace Corsinvest.ProxmoxVE.Admin.Module.Bots.Components.Widgets;

public partial class BotStatus(IAdminService adminService,
                            ISettingsService settingsService,
                            IEnumerable<IHostedService> hostedServices) : WidgetThumbDetailsBase<object>(adminService, settingsService)
{
    protected override Task RefreshDataAsyncInt()
    {
        var clusterNames = GetClusterNames<Module, Settings>()
                            .Where(a => SettingsService.GetForModule<Module, Settings>(a).Telegram.Enabled)
                            .ToList();

        if (clusterNames.Count == 0)
        {
            Status = WidgetState.NotConfigured;
            Count = 0;
            Items = [];
            Message = L["Module not configured!"];
            return Task.CompletedTask;
        }

        var botgramService = hostedServices.OfType<BotgramService>().First();

        Items = [.. clusterNames.Where(a => !botgramService.IsRunning(a))
                                .Select(a => new Data(clusterNames.Count == 1
                                                        ? botgramService.GetStartError(a) ?? L["Not running"]
                                                        : $"{a}: {botgramService.GetStartError(a) ?? L["Not running"]}",
                                                      1,
                                                      $"{UrlHelper.ModuleUrl("bots", a)}/telegram"))];

        Count = Items.Count();
        Status = Count > 0 ? WidgetState.Issues : WidgetState.Ok;

        var lastUpdate = clusterNames.Select(botgramService.GetLastUpdate).Max();
        Message = lastUpdate.HasValue
                    ? L["Last activity: {0}", lastUpdate.Value.ToString("g")]
                    : L["Telegram bot"];

        return Task.CompletedTask;
    }
}
