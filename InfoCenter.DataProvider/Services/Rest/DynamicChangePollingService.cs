using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.Common.Settings;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary>
    /// Service which periodically checks query execution states through IRestServiceImplementation.
    /// It notifies clients (subscribers) via IQueryExecStateNotifier when a job is completed.
    ///
    /// Polling frequency is adaptive PER SESSION:
    /// - Sessions with active executions (WAITING/EXECUTING) are polled at HighDeltaPollFrequencyMs (default 200ms)
    /// - Sessions without active executions are polled at DefaultDeltaPollFrequencyMs (default 2000ms)
    /// This reduces unnecessary ICS get-items calls for idle sessions while keeping active sessions responsive.
    /// </summary>
    public class DynamicChangePollingService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly NavigationMenuHelper _navigationMenuHelper;
        private readonly int _defaultPollFrequencyMs;
        private readonly int _highPollFrequencyMs;

        // Tracks the last time each session was polled, for per-session adaptive frequency
        private readonly ConcurrentDictionary<string, DateTime> _lastPollTimes = new();

        // [ICW-296 DIAG] Tracks last logged state per execution to suppress duplicate log lines
        private readonly ConcurrentDictionary<int, QueryStateType> _diagLastLoggedState = new();
        private static readonly string _diagLogPath = Path.Combine(
            AppContext.BaseDirectory, "icw296_diag.log");
        private static readonly object _diagFileLock = new();

        /// <summary>
        /// Create QueryExecPollingService, expected to be registered as a hosted service
        /// </summary>
        /// <param name="serviceProvider">Service provider to query instances of other service by a scope.</param>
        /// <param name="appSettings">Application settings for polling frequencies.</param>
        public DynamicChangePollingService(IServiceProvider serviceProvider, IOptions<AppSettings> appSettings)
        {
            _serviceProvider = serviceProvider;
            _navigationMenuHelper = new NavigationMenuHelper(null);
            _defaultPollFrequencyMs = appSettings.Value.DefaultDeltaPollFrequencyMs;
            _highPollFrequencyMs = appSettings.Value.HighDeltaPollFrequencyMs;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            //TODO: Check that on first start of the background service load all existing query executions

            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = _serviceProvider.CreateScope();
                var pollTasksService = scope.ServiceProvider.GetRequiredService<IPollTasksService>(); // Get Singleton instance

                var trackedSessions = pollTasksService.GetTrackedSessions();
                if (trackedSessions.Count > 0)
                {
                    //service to fetch query execution state through REST call
                    var restService = scope.ServiceProvider.GetRequiredService<IRestServiceImplementation>();
                    var restObjService = scope.ServiceProvider.GetRequiredService<IICObjectsRepository>();

                    //service to notify subscribers about completed executions
                    var notifier = scope.ServiceProvider.GetRequiredService<IDynamicChangeNotifier>();

                    /// Logic of the changes notifications handling
                    /// ===========================================
                    ///
                    /// Conditions:
                    /// - userSession.LastDynamicChangeTime == null --> Dynamic items never loaded for the session
                    /// - userSession.LastDynamicChangeTime != null --> Latest change of dynamic objects loaded for the session
                    /// - lastChange (trackedSessionItem.Value) --> Time of last notification to the subscriber
                    ///
                    /// Constraints:
                    /// - Notification about changes should occur only once. Note that there is a delay between notification and reading of dynamic items by user.
                    ///
                    /// Conclusions:
                    /// - Don't check for updates at all if user did not read dynamic items before --> Don't check by get-items if userSession.LastDynamicChangeTime == null
                    /// - Don't notify subscriber, if session did not read dynamic items before --> Don't notify if userSession.LastDynamicChangeTime == null
                    /// - Check the changes by userSession.LastDynamicChangeTime, if it is not null (happens after user read the dynamic items first time)
                    /// - Notify subscriber only if previous notification max time is BEFORE the new max last time --> Notify if lastChange is BEFORE getItemsResult.MaxChangeDate
                    /// - After notification update the lastChange of tracked session.

                    // Clean up _lastPollTimes for sessions that are no longer tracked
                    foreach (var key in _lastPollTimes.Keys)
                    {
                        if (!trackedSessions.ContainsKey(key))
                            _lastPollTimes.TryRemove(key, out _);
                    }

                    var now = DateTime.UtcNow;

                    foreach (var trackedSessionItem in trackedSessions)
                    {
                        string sessionToken = trackedSessionItem.Key;
                        SessionContextDTO sessionContext = trackedSessionItem.Value.Item1;
                        DateTime? lastChange = trackedSessionItem.Value.Item2;

                        // Per-session adaptive polling: determine the required interval for this session
                        int sessionIntervalMs = pollTasksService.HasActiveExecutionsForSession(sessionToken)
                            ? _highPollFrequencyMs
                            : _defaultPollFrequencyMs;

                        // Skip this session if not enough time has elapsed since its last poll
                        if (_lastPollTimes.TryGetValue(sessionToken, out var lastPollTime))
                        {
                            var elapsedMs = (now - lastPollTime).TotalMilliseconds;
                            if (elapsedMs < sessionIntervalMs)
                                continue;
                        }

                        _lastPollTimes[sessionToken] = now;

                        try
                        {
                            if(sessionContext.LastDynamicChangeTime != null)
                            {
                                var levelScopes = sessionContext.LevelScopes;
                                var getItemsResult = await restObjService.GetICObjects(
                                    sessionToken,
                                    levelScopes,
                                    false,
                                    true,
                                    true,
                                    false,
                                    sessionContext.LastDynamicChangeTime);
                                // [ICW-296 DIAG] Log execution state changes returned raw from ICS get-items.
                                // Runs BEFORE any client-side filtering — confirms whether the ICS-277
                                // backend fix is returning EXECUTING items in delta polls.
                                // Remove once ICS-277 behaviour is confirmed.
                                foreach (var rawObj in getItemsResult.Objects.OfType<InfoCenter.Common.ICSObjects.ICQueryExecution>())
                                {
                                    if (!_diagLastLoggedState.TryGetValue(rawObj.Id, out var prevState) || prevState != rawObj.ExecState)
                                    {
                                        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [ICW-296 DIAG] ID={rawObj.Id}: {prevState} → {rawObj.ExecState}";
                                        lock (_diagFileLock)
                                            File.AppendAllText(_diagLogPath, line + Environment.NewLine);
                                        _diagLastLoggedState[rawObj.Id] = rawObj.ExecState;
                                    }
                                }

                                if (getItemsResult.MaxChangeDate != null && getItemsResult.Objects.Count() > 0)
                                {
                                    //Dynamic content change detected. Further conditions to notify the subscriber about changes:
                                    // - Notify subscriber only if previous notification max time (lastChange) is BEFORE the new max last time (getItemsResult.MaxChangeDate)
                                    if (lastChange == null // for the first request lastChange is null
                                        || lastChange < getItemsResult.MaxChangeDate)
                                    {
                                        pollTasksService.SetTrackedSession(sessionToken, getItemsResult.MaxChangeDate);

                                        //Notify listener about changes
                                        List<NavigationTreeItemDTO> navItemsChangeList = _navigationMenuHelper.BuildNavItemDTOs(
                                            new List<NavigationTreeItemDTO>(), getItemsResult.Objects);
                                        await notifier.NotifyStateChangedAsync(sessionToken, getItemsResult.MaxChangeDate.Value, navItemsChangeList);

                                        // Register newly discovered WAITING/EXECUTING executions for
                                        // high-frequency adaptive polling. Only ADD — never remove.
                                        // Removal is owned exclusively by QueryExecPollingService, which
                                        // calls RemoveQueryExecutions only after NotifyCompletionAsync has
                                        // fired. Removing here would race with that notification and cause
                                        // ExecuteQueryAsync callers to wait indefinitely.
                                        foreach (var item in navItemsChangeList)
                                        {
                                            if (item.NavigationType != NavigationType.QueryExecution) continue;

                                            if (item.ExecState == QueryStateType.WAITING || item.ExecState == QueryStateType.EXECUTING)
                                                pollTasksService.TrackExecutionState(item.Id, sessionContext, item.ExecState.Value);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            // Catch-log-continue per session: do not crash the entire BackgroundService
                            // when a single session encounters an error (e.g. expired session, network issue).
                            Console.WriteLine($"[DPS-DP] Error polling session {sessionToken}: {ex.Message}");
                        }
                    }
                }

                // Loop delay: use the high frequency interval to ensure responsive polling
                // for sessions with active executions. Idle sessions are throttled by the
                // per-session _lastPollTimes check above.
                await Task.Delay(_highPollFrequencyMs, stoppingToken);
            }
        }
    }
}
