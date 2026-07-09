using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Models;

namespace InfoCenter.DataProvider.Services.Interfaces
{
    /// <summary>
    /// Service to notify user about finished query execution
    /// </summary>
    public interface IMailNotificationService
    {
        /// <summary>
        /// Notify user who started the execution
        /// </summary>
        /// <param name="resultName">Name of the execution result</param>
        /// <param name="execId">If od the execution</param>
        /// <param name="finishTime">Time the execution finished</param>
        /// <param name="notificationParams">Further parameters for the email subject and body</param>
        /// <returns></returns>
        Task NotifyAsync(string? resultName, int? execId, DateTime? finishTime, QueryNotificationParameters notificationParams);

    }

}
