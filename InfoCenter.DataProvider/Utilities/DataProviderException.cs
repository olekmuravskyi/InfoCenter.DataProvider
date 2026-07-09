using InfoCenter.Common.Models;

namespace InfoCenter.DataProvider.Utilities
{
    /// <summary>
    /// Represents exceptions that occur during data provider operations.
    /// Wraps error details including custom error codes, messages, and sources.
    /// </summary>
    public class DataProviderException : Exception
    {
        private ErrorDetails _details;

        /// <summary>
        /// Gets the error details associated with the exception.
        /// </summary>
        public ErrorDetails Details { get { return _details; } }

        /// <summary>
        /// Initializes a new instance of the <see cref="DataProviderException"/> class 
        /// with a specified error message, error code, and an optional inner exception.
        /// </summary>
        /// <param name="message">The error message that explains the reason for the exception.</param>
        /// <param name="errCode">The custom error code associated with this exception.</param>
        /// <param name="innerException">The exception that caused the current exception, if any.</param>
        public DataProviderException(string message, int errCode, Exception? innerException = null)
            : base(message, innerException)
        {
            _details = new ErrorDetails
            {
                ErrorCode = errCode,
                ErrorMessage = message
            };
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DataProviderException"/> class 
        /// with a specified error message, error code, and error source.
        /// </summary>
        /// <param name="message">The error message that explains the reason for the exception.</param>
        /// <param name="errCode">The custom error code associated with this exception.</param>
        /// <param name="errSource">The source where the error originated.</param>
        public DataProviderException(string message, int errCode, string errSource)
            : base(message)
        {
            _details = new ErrorDetails
            {
                ErrorCode = errCode,
                ErrorMessage = message,
                ErrorSource = errSource
            };
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DataProviderException"/> class 
        /// using a fully constructed <see cref="ErrorDetails"/> object.
        /// </summary>
        /// <param name="details">An object containing detailed error information.</param>
        public DataProviderException(ErrorDetails details)
            : base(details.ErrorMessage)
        {
            _details = details;
        }
    }
}