using InfoCenter.Common.DTOs;
using InfoCenter.DataProvider.Services.Interfaces;
using System.Collections.Concurrent;

namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary>
    /// Service to Notify Clients (subscribers)
    /// </summary>
    public class DynamicChangeNotifier : IDynamicChangeNotifier
    {
        /// <summary>
        /// Stores subscribers keyed by query session ID, with callbacks to be invoked on changes of dynamic data.
        /// </summary>
        private readonly ConcurrentDictionary<string, Func<string, DateTime, List<NavigationTreeItemDTO>, Task>> _subscribers = new();


        public void Subscribe(string sessionId, Func<string, DateTime, List<NavigationTreeItemDTO>, Task> callback)
        {
            _subscribers[sessionId] = callback;
        }


        public void Unsubscribe(string sessionId)
        {
            _subscribers.TryRemove(sessionId, out _);
        }

        public async Task NotifyStateChangedAsync(string sessionId, DateTime newLastChange, List<NavigationTreeItemDTO> changes)
        {
            if (_subscribers.TryGetValue(sessionId, out var callback))
            {
                await callback(sessionId, newLastChange, changes);
            }
        }
    }
}
