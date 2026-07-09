using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.DataProvider.Models;
using System.Collections.Concurrent;

namespace InfoCenter.DataProvider.Services.Interfaces
{
    public interface IPollTasksService
    {
        /// <summary>
        /// Add query being executed to track its completion state
        /// </summary>
        /// <param name="execId">Id od the query execution</param>
        /// <param name="sessionContext">Original session id of the user who started the query execution.
        /// Important: This session Id is not relevant to track the state of executions in the background, 
        /// because a session can be expired during processing of the query</param>
        /// <param name="state">State of the task</param>
        /// <param name="notificationParams">Parameters for the email notification. 
        /// Can be replaced later by extended ICQueryExecution after ICS-138</param>
        /// <seealso cref="InfoCenter.DataProvider.Enums.QueryStateType"/>
        void AddQueryExecution(int execId, SessionContextDTO sessionContext, QueryStateType state, 
            QueryNotificationParameters notificationParams);

        
        /// <summary>
        /// Update query execution state
        /// </summary>
        /// <param name="execId">ID of query execution</param>
        /// <param name="state">New state of the query execution</param>
        /// <seealso cref="InfoCenter.DataProvider.Enums.QueryStateType"/>
        void SetQueryExecState(int execId, QueryStateType state);

        /// <summary>
        /// Remove query executions from track list
        /// </summary>
        /// <param name="queryExecutionIDs">List of query execution IDs</param>
        void RemoveQueryExecutions(List<int> queryExecutionIDs);

        /// <summary>
        /// List of active query executions:
        /// </summary>
        /// <returns>
        ///     Key: execId; 
        ///     Tuple value 1: query state
        ///     Tuple value 2: sessionID which started the query execution</returns>
        ConcurrentDictionary<int, Tuple<QueryStateType, SessionContextDTO>> GetActiveExecutions();

        /// <summary>
        /// Get the details for the email notification which has been supplied when ExecuteQueryAsync has been initiated
        /// </summary>
        /// <param name="execId">ID of query execution</param>
        /// <returns></returns>
        QueryNotificationParameters? GetNotificationParams(int execId);


        void AddTrackedSession(SessionContextDTO sessionContext, DateTime? maxLastChange);
        void SetTrackedSession(string sessionToken, DateTime? maxLastChange);

        void SetLastDynamicChangeTimeAndLevelScopesForTrackedSession(SessionContextDTO sessionContextDTO, DateTime? lastDynamicChangeTime);
        
        void RemoveTrackedSessions(List<string> sessionTokens);

        ConcurrentDictionary<string, Tuple<SessionContextDTO, DateTime?>> GetTrackedSessions();

        bool HasActiveExecutions();

        /// <summary>
        /// Checks whether a specific session has any active (WAITING or EXECUTING) query executions.
        /// Used by DynamicChangePollingService for per-session adaptive polling frequency.
        /// </summary>
        /// <param name="sessionToken">The session token to check</param>
        /// <returns>True if the session has at least one WAITING or EXECUTING execution</returns>
        bool HasActiveExecutionsForSession(string sessionToken);

        /// <summary>
        /// Registers an execution for state-change tracking and adaptive-frequency polling
        /// without requiring notification parameters.
        /// Used for executions discovered via initial dynamic load or delta polling that were
        /// not submitted through the current app instance (so no notification params exist).
        /// Does nothing if the execution is already tracked.
        /// </summary>
        void TrackExecutionState(int execId, SessionContextDTO sessionContext, QueryStateType state);

    }
}
