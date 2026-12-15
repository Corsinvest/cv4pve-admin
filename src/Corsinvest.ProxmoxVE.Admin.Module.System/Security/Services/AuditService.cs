/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.Security.Services;

public class AuditService(ILogger<AuditService> logger,
                          ICurrentUserService currentUserService,
                          IDbContextFactory<ModuleDbContext> dbContextFactory) : IAuditService
{
    public Type Render { get; } = typeof(Core.Components.SubscriptionRequired);

    public Task LogAsync(string action, bool success, string? details = null)
    {
        var userName = currentUserService.UserName;
        if (success)
        {
            logger.LogInformation("Successful {Action} for user: {UserName}. Details: {Details}", action, userName, details);
        }
        else
        {
            logger.LogWarning("Failed {Action} for user: {UserName}. Details: {Details}", action, userName, details);
        }

        return Task.CompletedTask;
    }

    public async Task<TResult> QueryAsync<TResult>(Func<IQueryable<AuditLog>, Task<TResult>> query)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await query(db.AuditLogs.AsNoTracking());
    }
}
