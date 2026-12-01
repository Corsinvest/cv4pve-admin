/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Modularity;
using Corsinvest.ProxmoxVE.Admin.Core.Notifier;
using DiagnosticApiSettings = Corsinvest.ProxmoxVE.Diagnostic.Api.Settings;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic;

public class Settings : JobScheduleBase, IModuleSettings, INotifierConfigurationsSettings
{
    public Settings() => CronExpression = "0 6 * * *";
    [Required] public string ClusterName { get; set; } = default!;
    public DiagnosticApiSettings ApiSettings { get; set; } = WithAdminDefaults(DiagnosticApiSettings.Standard());

    /// <summary>
    /// Defaults of the application on top of a profile of the library: the Debian Security Tracker check is on,
    /// because the server downloads its data once a day for every cluster.
    /// </summary>
    internal static DiagnosticApiSettings WithAdminDefaults(DiagnosticApiSettings settings)
    {
        settings.Cve.DebianTrackerEnabled = true;
        return settings;
    }

    public int Keep { get; set; } = 30;

    public IEnumerable<string> NotifierConfigurations { get; set; } = [];

    /// <summary>
    /// Attach the PDF report to scheduled notifications. Default: on.
    /// </summary>
    public bool NotifyPdf { get; set; } = true;

    /// <summary>
    /// Attach the Excel report to scheduled notifications. Default: off.
    /// </summary>
    public bool NotifyExcel { get; set; }
}
