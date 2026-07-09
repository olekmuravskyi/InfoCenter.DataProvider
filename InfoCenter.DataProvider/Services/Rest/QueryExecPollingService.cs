using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary>
    /// Service which periodically checks query execution states through IRestServiceImplementation.
    /// It notifies clients (subscribers) via IQueryExecStateNotifier when a job is completed.
    /// </summary>
    public class QueryExecPollingService : BackgroundService 
    {
        private readonly IServiceProvider _serviceProvider;

        /// <summary>
        /// Create QueryExecPollingService, expected to be registered as a hosted service
        /// </summary>
        /// <param name="serviceProvider">Service provider to query instances of other service by a scope.</param>
        public QueryExecPollingService(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            //TODO: On first start of the background service load all existing query executions


            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = _serviceProvider.CreateScope();
                var taskListService = scope.ServiceProvider.GetRequiredService<IPollTasksService>(); // Get Singleton instance

                var activeQueries = taskListService.GetActiveExecutions();
                if (activeQueries.Count > 0)
                {
                    //service to fetch query execution state through REST call
                    var restService = scope.ServiceProvider.GetRequiredService<IRestServiceImplementation>();
                    //service to notify subscribers about completed executions
                    var notifier = scope.ServiceProvider.GetRequiredService<IQueryExecStateNotifier>();
                    var mailNotifier = scope.ServiceProvider.GetRequiredService<IMailNotificationService>();

                    List<int> completedJobs = new();
                    foreach (var activeQueryItem in activeQueries)
                    {
                        int execId = activeQueryItem.Key;
                        QueryStateType queryStatePrevious = activeQueryItem.Value.Item1;
                        SessionContextDTO startSessionDTO = activeQueryItem.Value.Item2;

                        //TODO check which sessionId we have to use here. Session can expire while the task is still in progress.
                        //Will this invalidate the call of GetExecutionAsync() if the sessionId parameter is expired?

                        ICQueryExecution? queryExec = null;
                        try
                        {
                            queryExec = await restService.GetExecutionAsync(startSessionDTO.SessionToken, execId);
                            if (queryExec != null)
                            {
                                taskListService.SetQueryExecState(execId, queryExec.State);

                                //Query execution state changed, but not completed ==> Notify about changed state
                                if (queryStatePrevious != queryExec.State
                                    && queryExec.State != QueryStateType.FINISHED
                                    && queryExec.State != QueryStateType.FAILED)
                                {
                                    queryStatePrevious = queryExec.State;
                                    await notifier.NotifyStateChangedAsync(execId, queryExec.State);
                                }
                                
                                //Query execution finished ==> Notify about finished execution
                                else if (queryExec.State == QueryStateType.FINISHED
                                    || queryExec.State == QueryStateType.FAILED)
                                {
                                    completedJobs.Add(execId);
                                    await notifier.NotifyCompletionAsync(execId, queryExec.State);
                                    QueryNotificationParameters? notificationParams
                                        // = taskListService.GetNotificationParams(execId);
                                        = await GetOrRestoreNotificationParams(taskListService, restService, startSessionDTO.SessionToken, execId);

                                    // If not found in memory, restore from dataContainer (THIS IS THE KEY TICKET REQUIREMENT)
                                    if (notificationParams == null && !string.IsNullOrEmpty(queryExec.DataContainer))
                                    {
                                        try
                                        {
                                            notificationParams = System.Text.Json.JsonSerializer.Deserialize<QueryNotificationParameters>(queryExec.DataContainer);
                                            // Optionally cache it back in memory for future use
                                            // taskListService.SetNotificationParams(execId, notificationParams);
                                        }
                                        catch (Exception ex)
                                        {
                                            // Log deserialization error but continue
                                            // _logger.LogWarning($"Failed to deserialize notification parameters for query {execId}: {ex.Message}");
                                        }
                                    }

                                    if (notificationParams != null && queryExec.ExecutionFinishedTime != null)
                                    {
                                        TimeSpan? duration = queryExec.ExecutionFinishedTime - queryExec.ExecutionStartTime;
                                        if (duration?.TotalMilliseconds > notificationParams.MailNotifyThreshold)
                                        {
                                            await mailNotifier.NotifyAsync(queryExec.Name, execId, 
                                                queryExec.ExecutionFinishedTime, notificationParams);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex) //Exception happened during polling of query execution state -> Finish task as FAILED
                        {
                            taskListService.SetQueryExecState(execId, QueryStateType.FAILED);
                            completedJobs.Add(execId);
                            //Notify the subscriber about failed task
                            await notifier.NotifyCompletionAsync(execId, QueryStateType.FAILED);
                            QueryNotificationParameters? notificationParams
                                        // = taskListService.GetNotificationParams(execId);
                                        = await GetOrRestoreNotificationParams(taskListService, restService, startSessionDTO.SessionToken, execId);

                            // If not found in memory, restore from dataContainer
                            if (notificationParams == null && queryExec != null && !string.IsNullOrEmpty(queryExec.DataContainer))
                            {
                                try
                                {
                                    notificationParams = System.Text.Json.JsonSerializer.Deserialize<QueryNotificationParameters>(queryExec.DataContainer);
                                }
                                catch
                                {
                                    // Ignore deserialization errors in exception handler
                                }
                            }

                            if (notificationParams != null)
                                await mailNotifier.NotifyAsync(queryExec?.Name ?? "-", execId,
                                    queryExec?.ExecutionFinishedTime ?? DateTime.Now, notificationParams);
                        }
                    }

                    // Remove completed jobs
                    taskListService.RemoveQueryExecutions(completedJobs);
                }
                await Task.Delay(500, stoppingToken); // Poll every 200 ms
            }
        }

        private async Task<QueryNotificationParameters?> GetOrRestoreNotificationParams(
            IPollTasksService taskListService,
            IRestServiceImplementation restService,
            string sessionToken,
            int execId)
        {
            // Try memory first
            var notificationParams = taskListService.GetNotificationParams(execId);
            if (notificationParams != null)
                return notificationParams;

            // Restore from dataContainer
            try
            {
                var queryExec = await restService.GetExecutionAsync(sessionToken, execId);
                if (queryExec != null && !string.IsNullOrEmpty(queryExec.DataContainer))
                {
                    notificationParams = System.Text.Json.JsonSerializer.Deserialize<QueryNotificationParameters>(queryExec.DataContainer);
                    // Optionally cache back to memory
                    // taskListService.SetNotificationParams(execId, notificationParams);
                    return notificationParams;
                }
            }
            catch (Exception ex)
            {
                // Log and continue
                // _logger.LogWarning($"Failed to restore notification parameters for query {execId}: {ex.Message}");
            }

            return null;
        }

    }
}
