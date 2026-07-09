namespace InfoCenter.DataProvider.Models
{
    /// <summary>
    /// This class represents the information required for sending an email for a finished query execution
    /// </summary>
    public class QueryNotificationParameters
    {
        /// <summary>
        /// If true, the current exection will send email notification when finished
        /// </summary>
        public bool NotifyWhenFinished { get; set; }

        /// <summary>
        /// Send email only when query takes longer than <see cref="MailNotifyThreshold"/>, in milliseconds
        /// </summary>
        public int MailNotifyThreshold { get; set; }

        /// <summary>
        /// Recipient of the email notification (usually the user who started the query)
        /// </summary>
        public string MailRecipient { get; set; }

        /// <summary>
        /// Additional parameters to populate the email template parameters in subject and body
        /// </summary>
        public Dictionary<string, string> MailParameters { get; set; } = new Dictionary<string, string>();
    }
}
