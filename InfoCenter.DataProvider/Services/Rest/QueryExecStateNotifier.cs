using InfoCenter.Common.Enums;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Services.Interfaces;
using System.Collections.Concurrent;

namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary>
    /// Service to Notify Clients (subscribers)
    /// </summary>
    public class QueryExecStateNotifier : IQueryExecStateNotifier
    {
        private readonly IMailNotificationService _notificationService;

        public QueryExecStateNotifier(IMailNotificationService notificationService)
        {
            _notificationService = notificationService;
        }


        /// <summary>
        /// Stores subscribers keyed by query execution ID, with callbacks to be invoked on state changes.
        /// </summary>
        private readonly ConcurrentDictionary<int, Func<int, QueryStateType, Task>> _subscribers = new();

        /// <summary>
        /// Subscribes to a query execution's state change notification.
        /// </summary>
        /// <param name="execId">The ID of the query execution.</param>
        /// <param name="callback">The callback to invoke when the query's state changes.</param>
        public void Subscribe(int execId, Func<int, QueryStateType, Task> callback)
        {
            _subscribers[execId] = callback;
        }

        /// <summary>
        /// Unsubscribes from notifications for a given query execution.
        /// </summary>
        /// <param name="execId">The ID of the query execution.</param>
        public void Unsubscribe(int execId)
        {
            _subscribers.TryRemove(execId, out _);
        }

        /// <summary>
        /// Notifies a subscriber that the query execution has completed and removes the subscriber.
        /// </summary>
        /// <param name="execId">The ID of the query execution.</param>
        /// <param name="newState">The final state of the query execution.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task NotifyCompletionAsync(int execId, QueryStateType newState)
        {
            if (_subscribers.TryRemove(execId, out var callback))
            {
                await callback(execId, newState);
            }
        }

        /// <summary>
        /// Notifies a subscriber of a change in the query execution state without removing the subscriber.
        /// </summary>
        /// <param name="execId">The ID of the query execution.</param>
        /// <param name="newState">The new state of the query execution.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task NotifyStateChangedAsync(int execId, QueryStateType newState)
        {
            if (_subscribers.TryGetValue(execId, out var callback))
            {
                await callback(execId, newState);
            }
        }
    }
}
