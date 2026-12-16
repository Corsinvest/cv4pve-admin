/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core.Security.Auth.Permissions;

namespace Corsinvest.ProxmoxVE.Admin.Core.Security.Auth;

public static class SessionPermissions
{
    private static string BaseName { get; } = "Sessions";

    // The own sessions need no permission: this one is for the sessions of the other users
    public static Permission Manage { get; } = new(BaseName, nameof(Manage), "Send messages to and log out other users' sessions");
}
