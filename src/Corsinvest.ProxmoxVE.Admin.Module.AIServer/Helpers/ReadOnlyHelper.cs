/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace Corsinvest.ProxmoxVE.Admin.Module.AIServer.Helpers;

/// <summary>
/// Read-only mode of the MCP server: with it on, a tool that is not marked read-only answers with an error.
/// </summary>
public static class ReadOnlyHelper
{
    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Guard(IEnumerable<Type> toolTypes)
    {
        // A tool without the annotation counts as one that changes something
        HashSet<string> writeTools = [.. toolTypes.SelectMany(a => a.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                                                  .Select(a => (Method: a, Attribute: a.GetCustomAttribute<McpServerToolAttribute>()))
                                                  .Where(a => a.Attribute is { ReadOnly: false })
                                                  .Select(a => a.Attribute!.Name ?? JsonNamingPolicy.SnakeCaseLower.ConvertName(a.Method.Name))];

        return next => async (context, cancellationToken) =>
        {
            if (context.Params?.Name is { } name && writeTools.Contains(name))
            {
                using var scope = (context.Services ?? context.Server.Services!).GetRequiredService<IServiceScopeFactory>().CreateScope();
                var settings = scope.GetRequiredService<ISettingsService>().GetForModule<Module, Settings>(ApplicationHelper.AllClusterName);
                if (settings.ReadOnly)
                {
                    return new CallToolResult
                    {
                        Content = [new TextContentBlock { Text = JsonSerializer.Serialize(new { error = "AI Server is in read-only mode: the tools that change the cluster are disabled" }) }],
                        IsError = true
                    };
                }
            }

            return await next(context, cancellationToken);
        };
    }
}
