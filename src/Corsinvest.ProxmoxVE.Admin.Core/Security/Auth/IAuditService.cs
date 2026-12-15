/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;

public interface IAuditService
{
    Type Render { get; }

    Task LogAsync(string action, bool success, string? details = null);

    Task<TResult> QueryAsync<TResult>(Func<IQueryable<AuditLog>, Task<TResult>> query);
}
