/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Microsoft.Extensions.FileProviders;

namespace Corsinvest.ProxmoxVE.Admin.Core.Helpers;

public static class ThemeHelper
{
    public static string DefaultTheme { get; } = "fluent";

    // Theme selection is available only in Debug builds until the other themes are ready.
#if DEBUG
    public static bool AllowSelection { get; } = true;
#else
    public static bool AllowSelection { get; }
#endif
    private const string DarkSuffix = "-dark";
    private const string BaseSuffix = "-base.css";

    // A theme is listed when its four files (light, dark and their WCAG variants) are in wwwroot/css.
    public static IReadOnlyList<string> GetThemes(IFileProvider webRootFileProvider)
    {
        var files = webRootFileProvider.GetDirectoryContents("css")
                                       .Where(a => !a.IsDirectory)
                                       .Select(a => a.Name)
                                       .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return [.. files.Where(a => a.EndsWith(BaseSuffix, StringComparison.OrdinalIgnoreCase))
                        .Select(a => a[..^BaseSuffix.Length].ToLowerInvariant())
                        .Where(a => !a.EndsWith(DarkSuffix)
                                    && files.Contains($"{a}{DarkSuffix}{BaseSuffix}")
                                    && files.Contains($"{a}-wcag.css")
                                    && files.Contains($"{a}{DarkSuffix}-wcag.css"))
                        .Order()];
    }

    public static string Resolve(IFileProvider webRootFileProvider, params string?[] candidates)
    {
        if (!AllowSelection) { return DefaultTheme; }

        var themes = GetThemes(webRootFileProvider);
        return candidates.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a) && themes.Contains(a))
                ?? DefaultTheme;
    }

    public static bool IsDark(string? theme) => theme?.EndsWith(DarkSuffix) == true;
    public static string GetBaseTheme(string theme) => IsDark(theme) ? theme[..^DarkSuffix.Length] : theme;
    public static string GetTheme(string baseTheme, bool dark) => baseTheme + (dark ? DarkSuffix : string.Empty);
    private static readonly Dictionary<string, string> DisplayNames = new()
    {
        ["material3"] = "Material 3",
        ["material3expressive"] = "Material 3 Expressive"
    };

    public static string GetDisplayName(string theme)
        => DisplayNames.TryGetValue(theme, out var name)
            ? name
            : char.ToUpperInvariant(theme[0]) + theme[1..];
}
