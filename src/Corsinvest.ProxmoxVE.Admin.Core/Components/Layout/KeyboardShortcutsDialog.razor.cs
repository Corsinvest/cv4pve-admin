/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Components.Layout;

public partial class KeyboardShortcutsDialog(ShortcutService shortcutService) : IDisposable
{
    private IEnumerable<RadzenShortcut> Shortcuts
        => shortcutService.Shortcuts.Where(a => !a.Disabled && !string.IsNullOrEmpty(a.Description));

    protected override void OnInitialized() => shortcutService.Changed += OnShortcutsChanged;

    private void OnShortcutsChanged() => InvokeAsync(StateHasChanged);

    public void Dispose()
    {
        shortcutService.Changed -= OnShortcutsChanged;
        GC.SuppressFinalize(this);
    }
}
