/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using System.Linq.Expressions;
using Corsinvest.ProxmoxVE.Admin.Core.Models;

namespace Corsinvest.ProxmoxVE.Admin.Core.Services;

public interface IBackgroundJobService
{
    bool Delete(string jobId);
    bool Delete(string jobId, string fromState);
    string Enqueue(Expression<Action> methodCall);
    string Enqueue(Expression<Func<Task>> methodCall);
    string Enqueue<T>(Expression<Action<T>> methodCall);
    string Enqueue<T>(Expression<Func<T, Task>> methodCall);

    string Schedule(Expression<Action> methodCall, DateTimeOffset enqueueAt);
    string Schedule(Expression<Action> methodCall, TimeSpan delay);
    string Schedule(Expression<Func<Task>> methodCall, DateTimeOffset enqueueAt);
    string Schedule(Expression<Func<Task>> methodCall, TimeSpan delay);
    string Schedule<T>(Expression<Action<T>> methodCall, DateTimeOffset enqueueAt);
    string Schedule<T>(Expression<Action<T>> methodCall, TimeSpan delay);
    string Schedule<T>(Expression<Func<T, Task>> methodCall, DateTimeOffset enqueueAt);
    string Schedule<T>(Expression<Func<T, Task>> methodCall, TimeSpan delay);

    void Schedule(string recurringJobId, Expression<Action> methodCall, string cronExpression, TimeZoneInfo timezone);
    void Schedule(string recurringJobId, Expression<Func<Task>> methodCall, string cronExpression, TimeZoneInfo timezone);
    void Schedule<T>(string recurringJobId, Expression<Action<T>> methodCall, string cronExpression, TimeZoneInfo timezone);
    void Schedule<T>(string recurringJobId, Expression<Func<T, Task>> methodCall, string cronExpression, TimeZoneInfo timezone);

    void RemoveIfExists(string recurringJobId);
    void TriggerJob(string recurringJobId);

    string MakeJobId<T>(string clusterName, params object?[] args);

    void ScheduleOrRemove<T>(Expression<Func<T, Task>> methodCall,
                             string cronExpression,
                             bool enabled,
                             string clusterName,
                             params object?[] args);

    // As above, with the cron expression and the ping URL of the schedule
    void ScheduleOrRemove<T>(Expression<Func<T, Task>> methodCall,
                             IJobSchedule schedule,
                             bool enabled,
                             string clusterName,
                             params object?[] args);

    void RemoveIfExists<T>(string clusterName, params object?[] args);

    // Removes the recurring jobs of the clusters that are not in the list: deleted, or disabled
    int RemoveForMissingClusters(IEnumerable<string> clusterNames);

    int DeleteFails();
}
