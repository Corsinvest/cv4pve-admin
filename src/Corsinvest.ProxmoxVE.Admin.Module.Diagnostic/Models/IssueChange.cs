/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Models;

/// <summary>
/// An issue compared with the previous scan of the same cluster.
/// </summary>
public enum IssueChange
{
    Unchanged,
    New,
    Worsened,
    Improved
}
