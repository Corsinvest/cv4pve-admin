/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth.Permissions;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Cluster;

namespace Corsinvest.ProxmoxVE.Admin.Core.Helpers;

public static class UrlHelper
{
    public const string ModuleComponentUrl = "/module/";
    public static string SystemTasksUrl { get; set; } = default!;
    public static string SystemUrl { get; set; } = default!;
    public static string NewPveConfigUrl { get; set; } = default!;
    public static Permission? NewPveConfigPermission { get; set; }
    public static string ChangePasswordUrl { get; set; } = default!;

    public static string GetPveUrl(string baseAddress, string id) => $"{baseAddress}/#v1:0:={id}";

    public static string ModuleUrl(string slug, string clusterName) => $"{ModuleComponentUrl}{clusterName}/{slug}";

    /// <summary>
    /// Accept only a local relative path (e.g. "/foo/bar"). Reject null/empty, absolute URLs,
    /// protocol-relative (//host), or any form that could cause open redirect.
    /// Returns a safe default "/" otherwise.
    /// </summary>
    public static string SanitizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) { return "/"; }

        var trimmed = returnUrl.Trim();

        // Must be a relative path starting with single '/' and not '//' (protocol-relative)
        if (!trimmed.StartsWith('/') || trimmed.StartsWith("//")) { return "/"; }

        // Reject scheme-relative like "/\evil.com" or backslash tricks
        if (trimmed.Contains('\\')) { return "/"; }

        // The browser drops tabs and new lines: "/\t/evil.com" would become "//evil.com"
        if (trimmed.Any(char.IsControl)) { return "/"; }

        return trimmed;
    }

    public static string? GetClusterNameFromUrl(string url)
    {
        var absolutePath = new Uri(url).AbsolutePath;
        if (!absolutePath.StartsWith(ModuleComponentUrl)) { return null; }

        var segments = absolutePath[ModuleComponentUrl.Length..].Split('/');
        return segments.Length > 0 && !string.IsNullOrEmpty(segments[0])
            ? Uri.UnescapeDataString(segments[0])
            : null;
    }

    public static class Resources
    {
        public static string GetUrl(ClusterResource item, string clusterName)
             => item.ResourceType switch
             {
                 ClusterResourceType.Node => NodeUrl(item.Node, clusterName),
                 ClusterResourceType.Vm => VmUrl(item.VmId, clusterName),
                 ClusterResourceType.Unknown or ClusterResourceType.Storage or ClusterResourceType.Pool
                    or ClusterResourceType.Sdn or ClusterResourceType.All => "",

                 _ => "",
             };

        public static string VmUrl(long vmId, string clusterName)
            => $"{ModuleUrl("resources", clusterName)}/guests?vmid={vmId}";

        public static string NodeUrl(string node, string clusterName)
            => $"{ModuleUrl("resources", clusterName)}/nodes?node={node}";
    }
}
