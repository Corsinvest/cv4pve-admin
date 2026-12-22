/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Services;

public interface IAppearanceService
{
    string FaviconUrl { get; }
    string LoginLogoUrl { get; }
    string? SidebarLogoUrl { get; }
    string LoginWallpaperUrl { get; }
}

public class AppearanceService : IAppearanceService
{
    public static string DefaultLogoUrl { get; } = "images/logo.png";
    public static string DefaultLoginWallpaperUrl { get; } = "images/login-wallpaper.svg";

    public virtual string FaviconUrl => DefaultLogoUrl;
    public virtual string LoginLogoUrl => DefaultLogoUrl;
    public virtual string? SidebarLogoUrl => null;
    public virtual string LoginWallpaperUrl => DefaultLoginWallpaperUrl;
}
