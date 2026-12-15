/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Corsinvest.ProxmoxVE.Admin.Core.Security.Identity;
using ModelContextProtocol.Protocol;

namespace Corsinvest.ProxmoxVE.Admin.Module.AIServer.Helpers;

/// <summary>
/// Audit of the MCP activity: one row for each tool call, written once the tool has run.
/// </summary>
public static class ActivityHelper
{
    public static string ActionPrefix { get; } = "MCP.";
    public static string ToolActionPrefix { get; } = "MCP.Tool.";
    public static string AuthAction { get; } = "MCP.Auth";

    private const string TokenKey = "Token";
    private const string ArgumentsKey = "Arguments";
    private const string DurationKey = "Duration";
    private const string ErrorKey = "Error";

    public static string PermissionDeniedDetail { get; } = ErrorKey + ": Permission denied";
    private const int MaxErrorLength = 200;

    public static string GetToolName(string action)
        => action.StartsWith(ToolActionPrefix) ? action[ToolActionPrefix.Length..] : action;

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> AuditToolCall(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
        => async (context, cancellationToken) =>
        {
            var stopwatch = Stopwatch.StartNew();
            CallToolResult result;
            try
            {
                result = await next(context, cancellationToken);
            }
            catch (Exception ex)
            {
                await LogToolCallAsync(context, stopwatch.ElapsedMilliseconds, ex.Message);
                throw;
            }

            await LogToolCallAsync(context, stopwatch.ElapsedMilliseconds, GetError(result));
            return result;
        };

    private static async Task LogToolCallAsync(RequestContext<CallToolRequestParams> context, long elapsedMilliseconds, string? error)
    {
        using var scope = (context.Services ?? context.Server.Services!).GetRequiredService<IServiceScopeFactory>().CreateScope();
        var token = context.User?.Identity?.Name ?? scope.GetRequiredService<ICurrentUserService>().UserName;

        var details = new List<string>
        {
            $"{TokenKey}: {token}",
            $"{ArgumentsKey}: {FormatArguments(context.Params?.Arguments)}",
            $"{DurationKey}: {elapsedMilliseconds} ms"
        };
        if (error != null) { details.Add($"{ErrorKey}: {Shorten(error)}"); }

        await scope.GetRequiredService<IAuditService>().LogAsync(ToolActionPrefix + context.Params?.Name,
                                                                 error == null,
                                                                 string.Join('\n', details));

        scope.GetRequiredService<EventNotificationService>().Publish(new DataChangedNotification());
    }

    private static string FormatArguments(IEnumerable<KeyValuePair<string, JsonElement>>? arguments)
        => arguments?.Any() == true
            ? SensitiveDataHelper.FormatPairs(arguments.Select(a => KeyValuePair.Create<string, string?>(a.Key, a.Value.ToString())))
            : "none";

    private static string Shorten(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length > MaxErrorLength ? line[..MaxErrorLength] + "..." : line;
    }

    // A tool reports a problem as an error result or as a JSON object with an "error" property
    private static string? GetError(CallToolResult result)
    {
        var text = result.Content?.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        var error = GetErrorProperty(text);
        return result.IsError == true
                ? error ?? (string.IsNullOrWhiteSpace(text) ? "Tool error" : text)
                : error;
    }

    private static string? GetErrorProperty(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('{')) { return null; }

        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("error", out var error)
                    ? error.ValueKind == JsonValueKind.String ? error.GetString() : error.ToString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetDetail(string? details, string key)
    {
        if (string.IsNullOrEmpty(details)) { return null; }

        var prefix = key + ": ";
        return details.Split('\n')
                      .FirstOrDefault(a => a.StartsWith(prefix))?[prefix.Length..]
                      .Trim();
    }

    public static long? GetDuration(string? details)
    {
        var value = GetDetail(details, DurationKey);
        return value != null
               && value.EndsWith(" ms")
               && long.TryParse(value[..^3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var duration)
                ? duration
                : null;
    }
}
