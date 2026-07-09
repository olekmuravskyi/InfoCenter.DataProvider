using InfoCenter.Common.Enums;

namespace InfoCenter.DataProvider.Services.Interfaces
{
    public interface IQueryExecStateNotifier
    {
        /// <summary>
        /// Subscribe a callback which will be called after query execution finishes.
        /// </summary>
        /// <param name="execId">ID of the ICQueryExecution</param>
        /// <param name="callback">Callback to be called query execution processed</param>
        /// <seealso cref="InfoCenter.Common.ICSObjects.ICQueryExecution"/>
        void Subscribe(int execId, Func<int, QueryStateType, Task> callback);

        /// <summary>
        /// Remove subscribed callback of a query execution.
        /// Currently not used, because the unsubscription takes place in NotifyCompletionAsync
        /// </summary>
        /// <param name="execId">ID of the query execution to be unsubscribed</param>
        void Unsubscribe(int execId);

        /// <summary>
        /// Notify the callback registered by execId about updated execution
        /// </summary>
        /// <param name="execId">ID of the query execution to be notified about completion</param>
        /// <param name="newState">New state of the query execution</param>
        /// <returns></returns>
        Task NotifyStateChangedAsync(int execId, QueryStateType newState);

        /// <summary>
        /// Notify the callback registered by execId about completed execution
        /// </summary>
        /// <param name="execId">ID of the query execution to be notified about completion</param>
        /// <param name="newState">New state of the query execution</param>
        /// <returns></returns>
        Task NotifyCompletionAsync(int execId, QueryStateType newState);
    }
}
