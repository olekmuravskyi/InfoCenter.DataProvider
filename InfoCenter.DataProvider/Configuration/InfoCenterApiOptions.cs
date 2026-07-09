using System.Net;

namespace InfoCenter.DataProvider.Configuration
{
    /// <summary>
    /// Represents configuration settings for the InfoCenter API.
    /// These settings control base URL, schema information, caching, and retry logic.
    /// </summary>
    internal class InfoCenterApiOptions
    {
        /// <summary>
        /// Gets or sets the base URL of the InfoCenter API.
        /// </summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the identifier for the metadata schema used in validation.
        /// </summary>
        public string MetadataSchemaId { get; set; } = "http://infocenter.transware.de/ics-webservice/infocenter/get-metadata-payload-schema.json";

        /// <summary>
        /// Gets or sets the version number of the metadata schema.
        /// </summary>
        public int MetadataSchemaVersion { get; set; } = 1;

        /// <summary>
        /// Gets or sets the XML namespace used in metadata documents.
        /// </summary>
        public string XmlNamespace { get; set; } = "http://infocenter.transware.de/metadata/ic_metadata";

        /// <summary>
        /// Gets or sets the cache duration (in minutes) for metadata responses.
        /// </summary>
        public int CacheDurationMinutes { get; set; } = 30;

        /// <summary>
        /// Gets or sets the maximum number of retry attempts for failed API requests.
        /// </summary>
        public int MaxRetryAttempts { get; set; } = 3;

        /// <summary>
        /// Gets or sets the exponential backoff multiplier (in seconds) used between retry attempts.
        /// </summary>
        public int RetryBackoffMultiplierSeconds { get; set; } = 2;

        /// <summary>
        /// Gets or sets the list of HTTP status codes that should trigger a retry.
        /// </summary>
        public HttpStatusCode[] RetryStatusCodes { get; set; } = new[]
        {
            HttpStatusCode.RequestTimeout,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.GatewayTimeout,
            HttpStatusCode.InternalServerError
        };
    }
}
