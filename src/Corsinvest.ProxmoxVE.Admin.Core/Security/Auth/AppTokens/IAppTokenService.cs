/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Identity;

namespace Corsinvest.ProxmoxVE.Admin.Core.Security.Auth.AppTokens;

public interface IAppTokenService
{
    /// <summary>
    /// Generates a new AppToken. Returns the raw token string (shown once) and the saved entity.
    /// </summary>
    Task<(string RawToken, AppToken Token)> GenerateAsync(string name, string? ownerId, DateTime? expiresAt);

    /// <summary>
    /// Validates a raw token string. Returns a result including the status (Valid / NotFound / Inactive / Expired)
    /// and the matched token (if any). Useful for diagnostic audit logs.
    /// </summary>
    Task<AppTokenValidationResult> ValidateAsync(string rawToken);

    /// <summary>
    /// Revokes (deactivates) a token by id.
    /// </summary>
    Task RevokeAsync(Guid id);

    /// <summary>
    /// Deletes a token by id.
    /// </summary>
    Task DeleteAsync(Guid id);

    /// <summary>
    /// Regenerates the token secret for an existing token. Returns the new raw token string (shown once).
    /// All roles, permissions, name and settings are preserved.
    /// </summary>
    Task<string> RegenerateAsync(Guid id);

    /// <summary>
    /// Whether the current user can change tokens, regenerate included.
    /// </summary>
    Task<bool> CanEditAsync();

    /// <summary>
    /// Updates name, owner, active status and expiration of an existing token.
    /// </summary>
    Task<bool> UpdateAsync(Guid id, string name, string? ownerId, bool isActive, DateTime? expiresAt);

    Task<List<AppToken>> GetAllAsync();

    /// <summary>
    /// Returns tokens that have at least one permission matching any of the given keys.
    /// </summary>
    Task<List<AppToken>> GetByPermissionKeysAsync(IEnumerable<string> permissionKeys);

    /// <summary>
    /// Replaces all roles of the token with the given list.
    /// </summary>
    Task SetRolesAsync(Guid id, IEnumerable<string> roles);

    /// <summary>
    /// Syncs a defined set of roles on the token: adds missing ones, removes those no longer in the set.
    /// Roles outside the provided set (added by other sources) are not affected.
    /// </summary>
    Task SyncRolesAsync(Guid id, IEnumerable<string> roles);

    Task<AppToken?> GetByName(string name);

    Task<AppToken?> GetByIdAsync(Guid id);
}
