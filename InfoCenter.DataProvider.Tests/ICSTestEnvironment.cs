
using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using InfoCenter.Common.Settings;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Services.Rest;
using InfoCenter.Util.LoggingProviders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InfoCenter.DataProvider.Tests
{
    /// <summary>
    /// A class that describes the parameters for testing of lookups
    /// </summary>
    public class QueryParam
    {
        public QueryParam(string name, string value, ParamType type, IList<QueryParam>? lookups)
        {
            Name = name;
            Value = value;
            Type = type;
            Lookups = lookups;
        }

        public string Name { get; set; }

        public string Value { get; set; }

        public ParamType Type { get; set; }

        public IList<QueryParam>? Lookups { get; set; }

    }

    public class QueryTestParameters
    {
        /// <summary>
        /// The query file to be imported
        /// </summary>
        public string QueryFile { get; set; }

        /// <summary>
        /// Name of the query imported
        /// </summary>
        public string QueryName { get; set; }

        /// <summary>
        /// The folder query to be imported into
        /// </summary>
        public string TargetFolder { get; set; }

        /// <summary>
        /// Maximum wait time for query execution. 
        /// Currently not used, we don't limit waiting for test results atr the moment
        /// </summary>
        public int QueryMaxWaitTime { get; set; }

        /// <summary>
        /// Indicates whether the imported query should be removed after execution
        /// </summary>
        public bool RemoveQueryAfterTest { get; set; }

        /// <summary>
        /// Simulates a list of paramaters
        /// </summary>
        public List<QueryParam> QueryParams { get; set; } = new();

        /// <summary>
        /// Simulates a list of paramaters
        /// </summary>
        public Dictionary<int, string> QueryParamValues { get; set; } = new();

    }

    /// <summary>
    /// A class that describes the metadata of a parameter or lookup for testing of lookups
    /// </summary>
    public class LookupMetadata
    {
        public LookupMetadata(string name, int entityId, int fieldEntityId)
        {
            Name = name;
            EntityId = entityId;
            FieldEntityId = fieldEntityId;
        }

        public string Name { get; set; }

        public int? EntityId { get; set; }

        public int? FieldEntityId { get; set; }

    }

    public class ICSTestEnvironment : IAsyncDisposable
    {
        public IQueryExecStateNotifier QueryExecStateNotifier { get; set; }
        public IDynamicChangeNotifier DynChangeNotifier { get; set; }
        public IDataProviderService DataProvider { get; set; }

        public SessionContextDTO SessionContext { get; set; }

        public string SessionToken => SessionContext?.SessionToken ?? string.Empty;

        public FolderDTO? TargetFolder { get; set; }

        private CancellationTokenSource CancellationTokenSource;

        public ServiceProvider _serviceProvider;

        private bool _disposed;

        private Task _queryStatePollingTask;
        private Task _dynChangePollingTask;

        private QueryExecPollingService _queryStatePollingService;
        private DynamicChangePollingService _dynamicChangePollingService;


        private static readonly string TEST_USER = "USER1";
        private static readonly string TEST_PWD = "USER1";
        private static readonly string TEST_TENANT = "3910";

        private string _restServiceUrl;
        public string SchemaFolderPath { get; set; }
        public string YamlMailSchemaPath { get; set; }
        public string MailTemplatePath { get; set; }
        public int MaxQueryExecTimeSec { get; set; }

        private ICSTestEnvironment(string workDirectory, string restServiceUrl, string schemaFolderPath,
            string yamlMailSchemaPath, string mailTemplatePath, string dataContainerSchemaPath,
            string maxQueryExecTimeSec, string logFileName,
            string pollFrequencyDefault, string pollFrequencyHigh)
        {
            if (!string.IsNullOrEmpty(workDirectory))
                Directory.SetCurrentDirectory(workDirectory);

            _restServiceUrl = restServiceUrl;
            SchemaFolderPath = schemaFolderPath;
            YamlMailSchemaPath = yamlMailSchemaPath;
            MailTemplatePath = mailTemplatePath;

            // Parse MAX_QUERY_EXEC_TIME_SEC with default value of 60
            MaxQueryExecTimeSec = int.TryParse(maxQueryExecTimeSec, out int value) ? value : 60;

            Assert.IsTrue(_restServiceUrl != null, "SERVICE_URL parameter must be specified");

            // Parse polling frequency settings from environment variables (with defaults)
            int defaultPollMs = int.TryParse(pollFrequencyDefault, out int dfVal) ? dfVal : 2000;
            int highPollMs = int.TryParse(pollFrequencyHigh, out int hfVal) ? hfVal : 200;

            // Setup DI
            var services = new ServiceCollection();
            // Add logging
            services.AddLogging(configure =>
            {
                configure.ClearProviders(); // Remove default providers
                configure.AddProvider(
                    new FileLoggerProviderService(logFileName));
                configure.SetMinimumLevel(LogLevel.Debug);
            });

            var smtpSettings = new SmtpSettings
            {
                Host = "sandbox.smtp.mailtrap.io",
                Port = 587,
                Username = "e67faaea8eb544",
                Password = "6181996eb1e55f",
                EnableSsl = true,
                FromEmail = "dataswift-no-reply@transware.de",
                maxRetries = 3,
                retryDelayMilliseconds = 5000,
                timeoutMilliseconds = 300000
            };

            // Register AppSettings with polling frequency values for DynamicChangePollingService
            var appSettings = new AppSettings
            {
                DefaultDeltaPollFrequencyMs = defaultPollMs,
                HighDeltaPollFrequencyMs = highPollMs
            };
            services.AddSingleton<IOptions<AppSettings>>(Options.Create(appSettings));

            services.AddDataProviderServices(_restServiceUrl, false, SchemaFolderPath, YamlMailSchemaPath,
                MailTemplatePath, dataContainerSchemaPath, smtpSettings);

            _serviceProvider = services.BuildServiceProvider();

            // QueryExecPollingService is designed as a background hosted service
            // which does not start automatically in a test context – It is normally
            // managed by IHostedService in a real application.
            // Solution: start QueryExecPollingService manually here in the init of environment and stop it in dispose of the environment.

            var loggerFactory = _serviceProvider.GetRequiredService<ILoggerFactory>();

            _queryStatePollingService = new QueryExecPollingService(_serviceProvider);
            _dynamicChangePollingService = new DynamicChangePollingService(_serviceProvider, Options.Create(appSettings));

            CancellationTokenSource = new CancellationTokenSource();
            _queryStatePollingTask = _queryStatePollingService.StartAsync(CancellationTokenSource.Token);
            _dynChangePollingTask = _dynamicChangePollingService.StartAsync(CancellationTokenSource.Token);

            DataProvider = _serviceProvider.GetRequiredService<IDataProviderService>();
            QueryExecStateNotifier = _serviceProvider.GetRequiredService<IQueryExecStateNotifier>();
            DynChangeNotifier = _serviceProvider.GetRequiredService<IDynamicChangeNotifier>();
        }

        private async Task ConnectAsync()
        {
            // Get session as before
            var loginResult = await DataProvider.GetSession(TEST_USER, TEST_PWD, TEST_TENANT,
                new List<LevelScope> { LevelScope.USER, LevelScope.TENANT, LevelScope.INSTANCE });
            Assert.That(loginResult.Success, loginResult.ErrorDetails?.ErrorMessage);

            SessionContext = new SessionContextDTO
            {
                SessionToken = loginResult.Data.SessionToken,
                LevelScopes = loginResult.Data.LevelScopes ?? new List<LevelScope> { LevelScope.USER, LevelScope.TENANT, LevelScope.INSTANCE },
                UserId = loginResult.Data.UserId,
                TenantCode = TEST_TENANT,
                Login = TEST_USER,
                LastDynamicChangeTime = null // Initially null
            };
        }


        /// <summary>
        /// Init the test folder and create if not exist
        /// </summary>
        /// <param name="targetFolderName"></param>
        /// <returns></returns>
        public async Task InitTestFolder(string targetFolderName)
        {
            //create folder if not exist
            var testFolderRes = await DataProvider.GetFolderAsync(SessionContext, targetFolderName);
            if (!testFolderRes.Success)
            {
                var rootFolderRes = await DataProvider.GetFolderAsync(SessionContext, "/");
                Assert.That(rootFolderRes.Success, Is.True, rootFolderRes.ErrorDetails?.ErrorMessage);
                testFolderRes = await DataProvider.CreateFolderAsync(SessionContext,
                    rootFolderRes.Data.Id, targetFolderName);
                Assert.That(testFolderRes.Success, Is.True, testFolderRes.ErrorDetails?.ErrorMessage);
                TargetFolder = testFolderRes.Data;
            }
            else
            {
                TargetFolder = testFolderRes.Data;
            }
        }

        /// <summary>
        /// Import query
        /// </summary>
        /// <param name="queryFile"></param>
        /// <param name="queryName"></param>
        /// <returns></returns>
        public async Task<QueryDTO?> ImportQuery(string queryFile, string queryName)
        {
            string base64Content = File.ReadAllText(Path.Combine(SchemaFolderPath, queryFile));
            var importRes = await DataProvider.ImportQueryAsync(SessionContext, TargetFolder.Id, queryName, base64Content);
            Assert.That(importRes.Success, Is.True, importRes.ErrorDetails?.ErrorMessage ??
                $"Error importing query {queryFile}");
            return importRes.Data;
        }

        public static async Task<ICSTestEnvironment> CreateEnvAsync(string workDirectory, string restServiceUrl,
            string schemaFolderPath, string yamlMailSchemaPath, string mailTemplatePath, string dataContainerSchemaPath,
            string maxQueryExecTimeSec = null, string logFileName = null,
            string pollFrequencyDefault = null, string pollFrequencyHigh = null)
        {
            var _instance = new ICSTestEnvironment(workDirectory, restServiceUrl, schemaFolderPath,
                yamlMailSchemaPath, mailTemplatePath, dataContainerSchemaPath, maxQueryExecTimeSec, logFileName,
                pollFrequencyDefault, pollFrequencyHigh);
            await _instance.ConnectAsync();
            return _instance;
        }

        /// <summary>
        /// Execute query and optionally wait for its completion
        /// </summary>
        /// <param name="query">The query</param>
        /// <param name="paramValues">parameter values for execution to be started</param>
        /// <param name="mailNotify">supply email parameters if mail notification to be sent on completion</param>
        /// <param name="waitExecutionFinish"></param>
        /// <returns>Execution state, successful or failed</returns>
        public async Task<Response<QueryExecutionDTO>> ExecuteQueryAsync(QueryDTO query, Dictionary<int, string> paramValues,
            string resultName = null, bool mailNotify = false, bool waitExecutionFinish = true)
        {
            Response<QueryExecutionDTO> queryExecStateRes;
            if (mailNotify)
            {
                // Send sample value in dataContainer property (ticket requirement)
                var testMailParameters = new Dictionary<string, string>
                {
                    ["result-name"] = query.Name,
                    ["salutation"] = "Sehr geehrter Herr",
                    ["firstname"] = "Hans",
                    ["surname"] = "Mustermann",
                    ["custom-param"] = "dataContainer-test-value", // Sample value for testing
                    ["department"] = "QA Team",
                    ["test-scenario"] = "unit-test-notification",
                    ["query-id"] = query.Id.ToString(),
                    ["execution-timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                };

                queryExecStateRes = await DataProvider.ExecuteQuery(SessionContext, query.Id, paramValues, null,
                    true, // notifyWhenFinished
                    maxRecords: null,
                    0,   // mailNotifyThreshold (50ms - short threshold for testing)
                    "ag@transware.de", // mailRecipient
                    testMailParameters,
                    resultNameMatch: resultName); // mailParameters - these get serialized to dataContainer
            }
            else
            {
                queryExecStateRes = await DataProvider.ExecuteQuery(SessionContext, query.Id, paramValues,
                    sortColumnsAscending: null, notifyWhenFinished: false, resultNameMatch: resultName);
            }

            //Wait for query completion only of query exec start was successful
            if (queryExecStateRes.Success && waitExecutionFinish)
            {
                var queryStateExec = queryExecStateRes.Data as QueryExecutionDTO;
                QueryStateType? curState = queryStateExec.State;

                // Subscribe to query state updates to test notification integration
                QueryExecStateNotifier.Subscribe(queryStateExec.Id, async (execId, newState) =>
                {
                    if (newState == QueryStateType.FINISHED || newState == QueryStateType.FAILED)
                    {
                        queryExecStateRes = await DataProvider.GetExecutionAsync(SessionContext, queryStateExec.Id);
                        curState = newState;
                    }
                });

                // Wait for query completion
                while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
                {
                    await Task.Delay(200);
                }
            }
            return queryExecStateRes;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                await DataProvider.LogoutAsync(SessionContext);

                CancellationTokenSource?.Cancel();
                CancellationTokenSource?.Dispose();
                await _queryStatePollingTask;
                await _dynChangePollingTask;
                _queryStatePollingService?.Dispose();
                _dynamicChangePollingService?.Dispose();

                // Dispose the ServiceProvider to clean up resources
                _serviceProvider?.Dispose();
                _disposed = true;
            }
        }
    }
}
