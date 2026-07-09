using System;
using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.DataProvider.Services.Rest;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;


namespace InfoCenter.DataProvider.Tests
{
    [TestFixture]
    public class GetSessionDelegateFunctionalTests
    {
        private ICSTestEnvironment _env;
        private ILogger<GetSessionDelegateFunctionalTests> _logger;
        private QueryDTO _queryDTO; // Store for cleanup in teardown
        private int _executionId; // Store execution ID for cleanup

        // Environment variables (loaded from .runsettings)
        private string _surrogateUserName;
        private string _surrogateUserPwd;
        private string _authProviderServiceUrl;
        private string _authProviderServiceUser;
        private string _authProviderServicePwd;

        // Test configuration defined as variables (from ICW-128 and Python test)
        private readonly string _testUserLogin = "tw1";
        private readonly string _testUserEmail = "support@transwareag.com";
        private readonly string _tenantCode = "3910";
        private readonly string _aciService = "DB36";

        [SetUp]
        public async Task Setup()
        {
            // Load environment variables from .runsettings
            _surrogateUserName = Environment.GetEnvironmentVariable("SURROGATE_USER_NAME") ?? "icsauthservice";
            _surrogateUserPwd = Environment.GetEnvironmentVariable("SURROGATE_USER_PWD") ?? "xCvGK_!sQL5tzuL23";
            _authProviderServiceUrl = Environment.GetEnvironmentVariable("AUTH_PROVIDER_SERVICE_URL") ??
                "https://icd-authmockup.transware-ag.de/restapi/zentralperson/aciservice/{aciService}/kunde/{kundenNr}/userName/{userName}";
            _authProviderServiceUser = Environment.GetEnvironmentVariable("AUTH_PROVIDER_SERVICE_USER") ?? "tw3";
            _authProviderServicePwd = Environment.GetEnvironmentVariable("AUTH_PROVIDER_SERVICE_PWD") ?? "PwdOfUserTW3";

            // Initialize test environment (similar to LookupTests)
            _env = await ICSTestEnvironment.CreateEnvAsync(
                workDirectory: Environment.GetEnvironmentVariable("NUNIT_WORK_DIRECTORY"),
                restServiceUrl: Environment.GetEnvironmentVariable("SERVICE_URL"),
                schemaFolderPath: Environment.GetEnvironmentVariable("JSON_SCHEMA_PATH"),
                yamlMailSchemaPath: Environment.GetEnvironmentVariable("YAML_MAIL_SCHEMA_PATH"),
                mailTemplatePath: Environment.GetEnvironmentVariable("MAIL_TEMPLATE_PATH"),
                dataContainerSchemaPath: Environment.GetEnvironmentVariable("DATA_CONTAINER_SCHEMA_PATH"),
                maxQueryExecTimeSec: Environment.GetEnvironmentVariable("MAX_QUERY_EXEC_TIME_SEC"),
                logFileName: "InfoCenter.DataProvider.Tests.GetSessionDelegateTests.log",
                pollFrequencyDefault: Environment.GetEnvironmentVariable("POLL_FREQUENCY_DEFAULT"),
                pollFrequencyHigh: Environment.GetEnvironmentVariable("POLL_FREQUENCY_HIGH"));
            _logger = _env._serviceProvider.GetRequiredService<ILogger<GetSessionDelegateFunctionalTests>>();
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"SETUP: {testName}");
        }

        [TearDown]
        public async Task TearDown()
        {
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"TEARDOWN: {testName}");

            // Clean up execution if it was created
            if (_executionId > 0 && _env?.SessionContext != null)
            {
                try
                {
                    var deleteExecResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Delete);
                    if (!deleteExecResult.Success)
                    {
                        _logger.LogWarning($"Failed to delete execution {_executionId}: {deleteExecResult.ErrorDetails?.ErrorMessage}");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning($"Error during execution cleanup: {ex.Message}");
                }
                finally
                {
                    _executionId = 0;
                }
            }

            // Clean up query if it was created
            if (_queryDTO != null && _env?.SessionContext != null)
            {
                try
                {
                    var deleteResult = await _env.DataProvider.RemoveQueryAsync(_env.SessionContext, _queryDTO.Id);
                    if (!deleteResult.Success)
                    {
                        _logger.LogWarning($"Failed to delete query {_queryDTO.Id}: {deleteResult.ErrorDetails?.ErrorMessage}");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning($"Error during query cleanup: {ex.Message}");
                }
                finally
                {
                    _queryDTO = null;
                }
            }

            await _env.DisposeAsync();
        }

        [Test]
        [Description("Test GetSessionDelegate with invalid surrogate credentials")]
        public async Task Test_GetSessionDelegate_InvalidSurrogateCredentials_Fails()
        {
            // Skip if test environment is not available
            var oidcAuthority = Environment.GetEnvironmentVariable("OIDC_AUTHORITY");
            if (string.IsNullOrEmpty(oidcAuthority) || !oidcAuthority.Contains("oidc.transware-ag.de"))
            {
                Assert.Ignore("Test environment not available (OIDC_AUTHORITY not set or not pointing to test Keycloak)");
            }

            // Arrange - Invalid surrogate username
            var claims = new Dictionary<string, string>
            {
                { "nameidentifier", "4be1c624-0d09-42e1-ae84-7e3f7aa4c64d" },
                { "preferred_username", _testUserLogin },
                { "emailaddress", _testUserEmail }
            };

            // Act
            var result = await _env.DataProvider.GetSessionDelegate(
                "", // Invalid surrogate username
                _surrogateUserPwd,
                _tenantCode,
                _aciService,
                _authProviderServiceUrl,
                _authProviderServiceUser,
                _authProviderServicePwd,
                claims,
                new[] { LevelScope.USER, LevelScope.INSTANCE },
                CancellationToken.None);

            // Assert
            Assert.That(result.Success, Is.False, "Login delegate should fail with invalid surrogate username");
            Assert.That(result.ErrorDetails.ErrorMessage, Does.Contain("Invalid surrogate username"), "Expected invalid surrogate username error");
        }

        [Test]
        [Description("Test GetSessionDelegate with empty claims")]
        public async Task Test_GetSessionDelegate_EmptyClaims_Fails()
        {
            // Skip if test environment is not available
            var oidcAuthority = Environment.GetEnvironmentVariable("OIDC_AUTHORITY");
            if (string.IsNullOrEmpty(oidcAuthority) || !oidcAuthority.Contains("oidc.transware-ag.de"))
            {
                Assert.Ignore("Test environment not available (OIDC_AUTHORITY not set or not pointing to test Keycloak)");
            }

            // Arrange - Empty claims
            var emptyClaims = new Dictionary<string, string>();

            // Act
            var result = await _env.DataProvider.GetSessionDelegate(
                _surrogateUserName,
                _surrogateUserPwd,
                _tenantCode,
                _aciService,
                _authProviderServiceUrl,
                _authProviderServiceUser,
                _authProviderServicePwd,
                emptyClaims,
                new[] { LevelScope.USER, LevelScope.INSTANCE, LevelScope.TENANT },
                CancellationToken.None);

            // Assert
            Assert.That(result.Success, Is.False, "Login delegate should fail with empty claims");
            Assert.That(result.ErrorDetails.ErrorMessage, Does.Contain("Invalid claims"), "Expected invalid claims error");
        }

        [Test]
        [Description("Test GetSessionDelegate followed by query execution")]
        public async Task Test_GetSessionDelegate_ThenExecuteQuery_Success()
        {
            // Skip if test environment is not available
            var oidcAuthority = Environment.GetEnvironmentVariable("OIDC_AUTHORITY");
            if (string.IsNullOrEmpty(oidcAuthority) || !oidcAuthority.Contains("oidc.transware-ag.de"))
            {
                Assert.Ignore("Test environment not available (OIDC_AUTHORITY not set or not pointing to test Keycloak)");
            }

            // Arrange - Simulate Keycloak claims
            var claims = new Dictionary<string, string>
            {
                { "nameidentifier", "4be1c624-0d09-42e1-ae84-7e3f7aa4c64d" },
                { "preferred_username", _testUserLogin },
                { "givenname", "Marcel Drumm" },
                { "surname", "TW1" },
                { "emailadress", _testUserEmail }
            };

            var levelScopes = new[] { LevelScope.USER, LevelScope.INSTANCE, LevelScope.TENANT };

            // Act - Login
            var loginResult = await _env.DataProvider.GetSessionDelegate(
                _surrogateUserName,
                _surrogateUserPwd,
                _tenantCode,
                _aciService,
                _authProviderServiceUrl,
                _authProviderServiceUser,
                _authProviderServicePwd,
                claims,
                levelScopes,
                CancellationToken.None);

            Assert.That(loginResult.Success, Is.True, $"Login delegate failed: {loginResult.ErrorDetails?.ErrorMessage}");
            Assert.That(loginResult.Data, Is.Not.Null, "Session data should not be null");

            // Update session context
            _env.SessionContext = new SessionContextDTO
            {
                SessionToken = loginResult.Data.SessionToken,
                UserId = loginResult.Data.UserId,
                TenantCode = loginResult.Data.TenantCode,
                Login = loginResult.Data.Login,
                LevelScopes = loginResult.Data.LevelScopes
            };

            var testParam = new QueryTestParameters
            {
                QueryFile = "runtime\\query-examples\\query3\\query.icx",
                QueryName = "archive_test_query_1",
                TargetFolder = "test_archive",
                QueryMaxWaitTime = 30,
                RemoveQueryAfterTest = true,
                QueryParams = new()
                    {
                        new QueryParam("Arbeitgeber", "10001572353", ParamType.Lookup, lookups: null),
                        new QueryParam("Familienstand", "V", ParamType.Lookup, lookups: null),
                        new QueryParam("Geschlecht", "W", ParamType.Lookup, lookups: null)
                    }
            };

            // Setup test folder and import query
            await _env.InitTestFolder(testParam.TargetFolder);

            _queryDTO = await _env.ImportQuery(
                "runtime\\query-examples\\query3\\query.icx",
                "archive_test_query_1");

            string importedQueryName = _queryDTO.Name;
            Console.WriteLine($"Query imported as: '{importedQueryName}' (ID: {_queryDTO.Id})");

            // Execute the query to create a real execution
            var queryParameters = new Dictionary<int, string>();

            foreach (var param in _queryDTO.Parameters)
            {
                var _testParam = testParam.QueryParams.FirstOrDefault(p => p.Name == param.Name);
                if (_testParam != null)
                {
                    queryParameters[param.Id] = _testParam.Value;
                }
            }

            var queryExecStateRes = await _env.ExecuteQueryAsync(_queryDTO, queryParameters, mailNotify: false, waitExecutionFinish: true);

            Assert.That(queryExecStateRes?.Success, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {queryExecStateRes.Data.State} for execId {queryExecStateRes.Data.Id}");
            Assert.That(queryExecStateRes.Data, Is.Not.Null, "Query execution data should not be null");

            _executionId = queryExecStateRes.Data.Id; // Store execution ID for cleanup

            Assert.That(queryExecStateRes.Data.ParameterValues?.Count > 0, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? "Query execution parameter values are empty");

            // Verify result metadata
            var resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, queryExecStateRes.Data.ResultID, NavigationType.Result);
            Assert.That(resultMetaData.Success, Is.True, resultMetaData.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata");
            Assert.That(resultMetaData.Data, Is.Not.Null, "Result metadata should not be null");
            var resultDto = resultMetaData.Data as ResultDTO;
            Assert.That(resultDto, Is.Not.Null, resultMetaData.ErrorDetails?.ErrorMessage ?? "Failed to get ResultDTO");

            // Query and execution cleanup moved to TearDown
        }
    }
}
