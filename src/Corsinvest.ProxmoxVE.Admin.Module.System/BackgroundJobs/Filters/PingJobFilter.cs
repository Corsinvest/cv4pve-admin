/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Collections.Concurrent;
using Corsinvest.ProxmoxVE.Admin.Core.TaskTracking;
using Hangfire.Server;

namespace Corsinvest.ProxmoxVE.Admin.Module.System.BackgroundJobs.Filters;

// The run of a scheduled job with a ping URL, with the tasks it started: a failed task makes the run failed
internal sealed class PingJobRun(string url)
{
    private static readonly AsyncLocal<PingJobRun?> _current = new();

    public static PingJobRun? Current
    {
        get => _current.Value;
        set => _current.Value = value;
    }

    public string Url { get; } = url;
    public ConcurrentBag<TaskItem> Tasks { get; } = [];

    public bool Failed => Tasks.Any(a => a.Status is TaskItemStatus.Failed
                                                  or TaskItemStatus.Cancelled
                                                  or TaskItemStatus.Abandoned);
}

// At the end of a scheduled run calls its ping URL (dead man's switch): as it is on success, with "/fail" on failure
internal class PingJobFilter(IServiceProvider serviceProvider) : IServerFilter
{
    private const string RecurringJobIdParameter = "RecurringJobId";
    private const string ItemName = "PingJobRun";
    private static readonly ConcurrentDictionary<string, string> _urls = new();

    public static void SetUrl(string recurringJobId, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            _urls.TryRemove(recurringJobId, out _);
        }
        else
        {
            _urls[recurringJobId] = url;
        }
    }

    public void OnPerforming(PerformingContext context)
    {
        var recurringJobId = context.GetJobParameter<string>(RecurringJobIdParameter);
        if (recurringJobId != null && _urls.TryGetValue(recurringJobId, out var url))
        {
            var run = new PingJobRun(url);
            PingJobRun.Current = run;
            context.Items[ItemName] = run;
        }
    }

    public void OnPerformed(PerformedContext context)
    {
        if (!context.Items.TryGetValue(ItemName, out var value) || value is not PingJobRun run) { return; }
        PingJobRun.Current = null;

        var failed = context.Exception != null || run.Failed;
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger<PingJobFilter>();
        try
        {
            var uri = new UriBuilder(run.Url);
            if (failed) { uri.Path = uri.Path.TrimEnd('/') + "/fail"; }

            using var client = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("HttpStrict");
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = client.GetAsync(uri.Uri).GetAwaiter().GetResult();

            logger.LogInformation("Ping of job {JobId} ({Result}): {StatusCode}",
                                  context.BackgroundJob.Id,
                                  failed ? "failed" : "succeeded",
                                  (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ping of job {JobId} not sent", context.BackgroundJob.Id);
        }
    }
}
