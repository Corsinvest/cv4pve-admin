/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
namespace Corsinvest.ProxmoxVE.Admin.Module.Bots.Helpers;

/// <summary>
/// Audit of the bot activity: one row for each message received.
/// </summary>
public static class ActivityHelper
{
    public static string ActionPrefix { get; } = "Bots.Telegram.";
    public static string MessageAction { get; } = ActionPrefix + "Message";
    public static string DeniedAction { get; } = ActionPrefix + "Denied";
    public static string ErrorAction { get; } = ActionPrefix + "Error";

    public static string ReplyCommand { get; } = "(reply)";

    private const string ClusterKey = "Cluster";
    private const string ChatKey = "Chat";
    private const string UserKey = "User";
    private const string CommandKey = "Command";

    public static string ClusterPrefix(string clusterName) => $"{ClusterKey}: {clusterName}\n";

    public static string FormatDetails(string clusterName, long chatId, string user, string command)
        => ClusterPrefix(clusterName)
           + $"{ChatKey}: {chatId}\n"
           + $"{UserKey}: {user}\n"
           + $"{CommandKey}: {command}";

    public static string GetCommand(string? text)
    {
        var word = text?.Trim().Split(' ', 2)[0];
        return string.IsNullOrEmpty(word) || !word.StartsWith('/') ? ReplyCommand : word.ToLowerInvariant();
    }

    public static string? GetCluster(string? details) => GetDetail(details, ClusterKey);
    public static string? GetChat(string? details) => GetDetail(details, ChatKey);
    public static string? GetUser(string? details) => GetDetail(details, UserKey);
    public static string? GetCommandDetail(string? details) => GetDetail(details, CommandKey);

    private static string? GetDetail(string? details, string key)
    {
        if (string.IsNullOrEmpty(details)) { return null; }

        var prefix = key + ": ";
        return details.Split('\n')
                      .FirstOrDefault(a => a.StartsWith(prefix))?[prefix.Length..]
                      .Trim();
    }
}

public class BotActivityNotification : EventArgsNotification;
