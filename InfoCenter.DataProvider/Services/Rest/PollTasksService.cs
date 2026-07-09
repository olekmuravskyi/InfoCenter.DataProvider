using InfoCenter.Common.Enums;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Models;
using System.Collections.Concurrent;
using InfoCenter.Common.DTOs;
using System;

namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary>
    /// Singleton service to manage list of active queries to be polled
    /// </summary>
    public class PollTasksService : IPollTasksService
    {
        /// <summary>
        /// Key: execId; Value 1: query state, Value 2: sessionID which started the query execution
        /// </summary>
        private readonly ConcurrentDictionary<int, Tuple<QueryStateType,SessionContextDTO>> _activeQueries = new();
        private readonly ConcurrentDictionary<int, QueryNotificationParameters> _notificationParams = new();
        private readonly ConcurrentDictionary<string, Tuple<SessionContextDTO, DateTime?>> _sessionContexts = new();

        // Lock object that will be used to synchronize list of active queries
        // during first access to the Singleton.
        private static readonly object _lock = new object();

        /// <summary>
        /// Adds a new query execution to the active queries list.
        /// </summary>
        /// <param name="execId">The ID of the query execution.</param>
        /// <param name="sessionContext">The session token that started the query.</param>
        /// <param name="state">The current state of the query.</param>
        public void AddQueryExecution(int execId, SessionContextDTO sessionContext, QueryStateType state,
            QueryNotificationParameters notificationParams)
        {
            lock (_lock)
            {
                _activeQueries[execId] = new Tuple<QueryStateType, SessionContextDTO>(state, sessionContext);
                _notificationParams[execId] = notificationParams;
            }
        }

        public void AddTrackedSession(SessionContextDTO sessionContext, DateTime? maxLastChange)
        {
            lock (_lock)
            {
                _sessionContexts[sessionContext.SessionToken] = new Tuple<SessionContextDTO, DateTime?>(sessionContext, maxLastChange);
            }
        }

        /// <summary>
        /// Updates the state of an existing query execution.
        /// </summary>
        /// <param name="execId">The ID of the query execution to update.</param>
        /// <param name="state">The new query state.</param>
        public void SetQueryExecState(int execId, QueryStateType state)
        {
            lock (_lock)
            {
                if (_activeQueries.TryGetValue(execId, out var queryExec))
                {
                    _activeQueries.TryUpdate(execId, new Tuple<QueryStateType, SessionContextDTO>(state, queryExec.Item2), queryExec);
                }
            }
        }

        public void SetLastDynamicChangeTimeAndLevelScopesForTrackedSession(SessionContextDTO sessionContextDTO,  DateTime? lastDynamicChangeTime)
        {
            lock (_lock)
            {
                if(_sessionContexts.TryGetValue(sessionContextDTO.SessionToken, out var sessionData))
                {
                    SessionContextDTO updatedSession = sessionData.Item1;
                    updatedSession.LastDynamicChangeTime = lastDynamicChangeTime;
                    updatedSession.LevelScopes = sessionContextDTO.LevelScopes;
                    var updatedTuple = new Tuple<SessionContextDTO, DateTime?>(updatedSession, sessionData.Item2);
                    _sessionContexts.TryUpdate(sessionContextDTO.SessionToken, updatedTuple, sessionData);
                }
            }
        }

        public void SetTrackedSession(string sessionToken, DateTime? maxLastChange)
        {
            lock (_lock)
            {
                if (_sessionContexts.TryGetValue(sessionToken, out var sessionData))
                {
                    var updatedTuple = new Tuple<SessionContextDTO, DateTime?>(sessionData.Item1, maxLastChange);
                    _sessionContexts.TryUpdate(sessionToken, updatedTuple, sessionData);
                }
            }
        }

        /// <summary>
        /// Removes completed or canceled query executions from the active queries list.
        /// </summary>
        /// <param name="queryExecutionIDs">List of query execution IDs to remove.</param>
        public void RemoveQueryExecutions(List<int> queryExecutionIDs)
        {
            lock (_lock)
            {
                // Remove completed jobs
                foreach (var execId in queryExecutionIDs)
                {
                    _activeQueries.TryRemove(execId, out var _);
                    _notificationParams.TryRemove(execId, out var _);
                }
            }
        }

        public void RemoveTrackedSessions(List<string> sessionTokens)
        {
            lock (_lock)
            {
                // Remove tracked sessions
                foreach (var sessionToken in sessionTokens)
                    _sessionContexts.TryRemove(sessionToken, out var removedItem);
            }
        }

        /// <summary>
        /// Gets the current dictionary of active query executions.
        /// </summary>
        /// <returns>A thread-safe dictionary of active queries.</returns>
        public ConcurrentDictionary<int, Tuple<QueryStateType, SessionContextDTO>> GetActiveExecutions()
        {
            return _activeQueries;
        }

        public QueryNotificationParameters? GetNotificationParams(int execId)
        {
            return _notificationParams.TryGetValue(execId, out var p) ? p : null;
        }

        public ConcurrentDictionary<string, Tuple<SessionContextDTO, DateTime?>> GetTrackedSessions()
        {
            return _sessionContexts;
        }

        public bool HasActiveExecutions()
        {
            return _activeQueries.Any(q =>
                q.Value.Item1 == QueryStateType.WAITING ||
                q.Value.Item1 == QueryStateType.EXECUTING);
        }

        public bool HasActiveExecutionsForSession(string sessionToken)
        {
            return _activeQueries.Any(q =>
                (q.Value.Item1 == QueryStateType.WAITING ||
                 q.Value.Item1 == QueryStateType.EXECUTING) &&
                q.Value.Item2.SessionToken == sessionToken);
        }

        /// <summary>
        /// Registers an execution for state-change tracking and adaptive-frequency polling
        /// without notification parameters. Does nothing if already tracked.
        /// </summary>
        public void TrackExecutionState(int execId, SessionContextDTO sessionContext, QueryStateType state)
        {
            lock (_lock)
            {
                if (!_activeQueries.ContainsKey(execId))
                    _activeQueries[execId] = new Tuple<QueryStateType, SessionContextDTO>(state, sessionContext);
            }
        }

    }
}
