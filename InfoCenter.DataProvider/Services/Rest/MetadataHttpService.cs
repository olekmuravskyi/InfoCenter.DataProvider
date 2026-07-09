using InfoCenter.Http.Configuration;
using InfoCenter.Http.Retry;
using InfoCenter.Http.Services;
using Microsoft.Extensions.Logging;

namespace InfoCenter.DataProvider.Services.Rest
{
    internal class MetadataHttpService : BaseHttpService
    {
        public MetadataHttpService(
            HttpClient client,
            IHttpClientConfig config,
            IHttpRetryPolicyProvider retryPolicy,
            ILogger<MetadataHttpService> logger)
            : base(client, config, retryPolicy, logger) { }
    }
}
