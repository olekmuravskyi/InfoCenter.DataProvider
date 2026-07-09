using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;

namespace InfoCenter.DataProvider.Services.Interfaces
{
    public interface IDynamicChangeNotifier
    {
        /// <summary>
        /// Subscribe a callback which will be called when dynamic data changes.
        /// </summary>
        /// <param name="sessionId">ID of the session to be notified</param>
        /// <param name="callback">Callback to be called query execution processed</param>
        /// <seealso cref="InfoCenter.Common.ICSObjects.ICQueryExecution"/>
        void Subscribe(string sessionId, Func<string, DateTime, List<NavigationTreeItemDTO>, Task> callback);
        
        /// <summary>
        /// Remove subscribed callback of a session
        /// Currently not used, because the unsubscription takes place in NotifyCompletionAsync
        /// </summary>
        /// <param name="sessionId">ID of the session to unsubscribe form dynamic change notifications</param>
        void Unsubscribe(string sessionId);

        /// <summary>
        /// Notify the callback about updated dynamic changes
        /// </summary>
        /// <param name="sessionId">ID of the session to be notified</param>
        /// <param name="newLastChange">New maxChangeDatetime from get-items</param>
        /// <returns></returns>
        Task NotifyStateChangedAsync(string sessionId, DateTime newLastChange, List<NavigationTreeItemDTO> changes);

    }
}
