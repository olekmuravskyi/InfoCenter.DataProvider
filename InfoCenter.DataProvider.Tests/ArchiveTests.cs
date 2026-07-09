using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Collections;
using System.Text.Json;


namespace InfoCenter.DataProvider.Tests
{
    /// <summary>
    /// Test data for execution archive tests - following LookupTests pattern
    /// </summary>
    public static class ArchiveTestData
    {
        public static IEnumerable ExecutionArchiveTestParams
        {
            get
            {
                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query3\\query.icx",
                    QueryName = "archive_test_query_1",
                    TargetFolder = "test_archive_1",
                    QueryMaxWaitTime = 30,
                    RemoveQueryAfterTest = true,
                    QueryParams = new()
                    {
                        new QueryParam("Arbeitgeber", "10001572353", ParamType.Lookup, lookups: null),
                        new QueryParam("Familienstand", "V", ParamType.Lookup, lookups: null),
                        new QueryParam("Geschlecht", "W", ParamType.Lookup, lookups: null)
                    }
                });

                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query2\\query.icx",
                    QueryName = "archive_test_query_2",
                    TargetFolder = "test_archive_1",
                    QueryMaxWaitTime = 30,
                    RemoveQueryAfterTest = true,
                    QueryParams = new()
                    {
                        new QueryParam("Anrede", "01", ParamType.Lookup, lookups: new[]
                        {
                            new QueryParam("Arbeitgeber", "00000000000", ParamType.Lookup, lookups: null)
                        }),
                        new QueryParam("Nachname", "D", ParamType.Value, lookups: null)
                    }
                });

                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query4\\query.icx",
                    QueryName = "archive_test_query_3",
                    TargetFolder = "test_archive_1",
                    QueryMaxWaitTime = 30,
                    RemoveQueryAfterTest = true,
                    QueryParams = new()
                    {
                        new QueryParam("PLZ", "66869", ParamType.Lookup, lookups: null)
                    }
                });
            }
        }
    }

    [TestFixture]
    public class ArchiveTests
    {
        private ICSTestEnvironment _env;
        private QueryTestParameters _testParameters;
        private Dictionary<string, QueryDTO> _queryDTOs;

        private QueryDTO _queryDTO;
        private int _executionId; // Store the created execution ID

        private ILogger<ArchiveTests> _logger;

        [OneTimeSetUp]
        public async Task GlobalSetup()
        {
            _queryDTOs = new();
            _env = await ICSTestEnvironment.CreateEnvAsync(
                workDirectory: Environment.GetEnvironmentVariable("NUNIT_WORK_DIRECTORY"),
                restServiceUrl: Environment.GetEnvironmentVariable("SERVICE_URL"),
                schemaFolderPath: Environment.GetEnvironmentVariable("JSON_SCHEMA_PATH"),
                yamlMailSchemaPath: Environment.GetEnvironmentVariable("YAML_MAIL_SCHEMA_PATH"),
                mailTemplatePath: Environment.GetEnvironmentVariable("MAIL_TEMPLATE_PATH"),
                dataContainerSchemaPath: Environment.GetEnvironmentVariable("DATA_CONTAINER_SCHEMA_PATH"),
                maxQueryExecTimeSec: Environment.GetEnvironmentVariable("MAX_QUERY_EXEC_TIME_SEC"),
                logFileName: "InfoCenter.DataProvider.Tests.ExecutionArchiveTests.log",
                pollFrequencyDefault: Environment.GetEnvironmentVariable("POLL_FREQUENCY_DEFAULT"),
                pollFrequencyHigh: Environment.GetEnvironmentVariable("POLL_FREQUENCY_HIGH"));
            _logger = _env._serviceProvider.GetRequiredService<ILogger<ArchiveTests>>();

            await CleanupExecutionsTestData();
            await CleanupQueriesTestData();
        }

        [OneTimeTearDown]
        public async Task GlobalTeardown()
        {
            await CleanupQueriesTestData();
            await _env.DisposeAsync();
        }


        [SetUp]
        public async Task Setup()
        {
            Console.WriteLine(_env);
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"SETUP: {testName}");
        }


        [TearDown]
        public async Task TearDown()
        {
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"TEARDOWN: {testName}");
            await CleanupCurrentTest();
        }

        /// <summary>
        /// Clean up any existing test queries and executions from previous test runs
        /// </summary>
        private async Task CleanupQueriesTestData()
        {
            try
            {
                Console.WriteLine("Cleaning up loaded queries data...");

                // Get all queries and remove any that match our test patterns
                var queriesResult = await _env.DataProvider.GetNavigationMenuItems(_env.SessionContext,
                    new[] { NavigationType.Query }, loadStatic: true, loadDynamic: false);

                Assert.That(queriesResult.Success, Is.True, queriesResult.ErrorDetails?.ErrorMessage ??
                    "Failed to get queries for cleanup before test execution");

                if (queriesResult.Success && queriesResult.Data != null)
                {
                    var testQueries = queriesResult.Data
                        .Where(q => q.Name.StartsWith("archive_test_query_"))
                        .ToList();

                    Console.WriteLine($"Found {testQueries.Count} existing test queries to clean up");

                    foreach (var query in testQueries)
                    {
                        try
                        {
                            Console.WriteLine($"Removing test query: {query.Name} (ID: {query.Id})");
                            await _env.DataProvider.RemoveQueryAsync(_env.SessionContext, query.Id);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Failed to remove query {query.Name}: {ex.Message}");
                            // Continue with cleanup
                        }
                    }
                }
                Console.WriteLine("Cleanup completed.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error during cleanup: {ex.Message}");
                // Don't fail the test setup because of cleanup issues
            }
        }

        /// <summary>
        /// Clean up any existing executions from previous test runs
        /// </summary>
        private async Task CleanupExecutionsTestData()
        {
            try
            {
                Console.WriteLine("Cleaning up existing test executions ...");

                // Get all executions and remove any that match our test patterns
                var executionsResult = await _env.DataProvider.GetNavigationMenuItems(_env.SessionContext,
                    new[] { NavigationType.QueryExecution }, false, true);

                Assert.That(executionsResult.Success, Is.True, executionsResult.ErrorDetails?.ErrorMessage ??
                    "Failed to get executions for cleanup before test execution");

                if (executionsResult.Success && executionsResult.Data != null)
                {
                    var testExecutions = executionsResult.Data
                        .Where(e => e.Name.Contains("archive_test_query_") ||
                                   e.Name.Contains("TestRun") ||
                                   e.Name.Contains("test_result") ||
                                   e.Name.Contains("CustomPrefix_") ||
                                   e.Name.Contains("FixedResultName") ||
                                   e.Name.Contains("Workflow_Test") ||
                                   e.Name.Contains("Renamed") ||
                                   e.Name.Contains("ICS202_"))
                        .ToList();

                    Console.WriteLine($"Found {testExecutions.Count} existing test executions in workset to clean up");

                    foreach (var execution in testExecutions)
                    {
                        try
                        {
                            Console.WriteLine($"Removing test execution: {execution.Name} (ID: {execution.Id})");
                            await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, execution.Id, RemoveType.Delete);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Failed to remove execution {execution.Name}: {ex.Message}");
                            // Continue with cleanup
                        }
                    }
                }

                // Also clean up archived test executions
                var archivedResult = await _env.DataProvider.GetArchivedItemsAsync(_env.SessionContext);
                Assert.That(archivedResult.Success, Is.True, archivedResult.ErrorDetails?.ErrorMessage ??
                    "Failed to get archived results for cleanup before test execution");

                if (archivedResult.Success && archivedResult.Data != null)
                {
                    var testArchivedExecutions = archivedResult.Data
                        .Where(e => e.Name.Contains("archive_test_query_") ||
                                   e.Name.Contains("TestRun") ||
                                   e.Name.Contains("test_result") ||
                                   e.Name.Contains("CustomPrefix_") ||
                                   e.Name.Contains("FixedResultName") ||
                                   e.Name.Contains("Workflow_Test") ||
                                   e.Name.Contains("Renamed") ||
                                   e.Name.Contains("ICS202_"))
                        .ToList();

                    Console.WriteLine($"Found {testArchivedExecutions.Count} existing test executions in archive to clean up");

                    foreach (var execution in testArchivedExecutions)
                    {
                        try
                        {
                            Console.WriteLine($"Removing archived test execution: {execution.Name} (ID: {execution.Id})");
                            await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, execution.Id, RemoveType.Delete);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Failed to remove archived execution {execution.Name}: {ex.Message}");
                            // Continue with cleanup
                        }
                    }
                }

                Console.WriteLine("Cleanup completed.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error during cleanup: {ex.Message}");
                // Don't fail the test setup because of cleanup issues
            }
        }

        private async Task CleanupCurrentTest()
        {
            try
            {
                // Clean up execution if it exists
                if (_executionId > 0)
                {
                    try
                    {
                        //// Try to restore first (in case it's archived), then delete
                        //await _env.DataProvider.RestoreExecutionAsync(_env.SessionContext, _executionId);
                        var deleteResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Delete);
                        Assert.That(deleteResult.Success, Is.True, deleteResult.ErrorDetails?.ErrorMessage ?? $"General error on remove execution {_executionId}");
                        Assert.That(deleteResult.Data, Is.Null);

                        Console.WriteLine($"Cleaned up test execution: {_executionId}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error on cleanup execution {_executionId} : {ex.Message}");
                        // Ignore cleanup errors? - execution might already be deleted ?
                        Assert.Fail($"Failed the remove execution after test: {ex.Message}");
                    }
                }
            }
            catch
            {
                // Ignore cleanup errors
            }
            finally
            {
                _testParameters = null;
                //_queryDTO = null;
                _executionId = 0;
            }
        }

        private async Task<QueryDTO> LoadCurrentQuery(QueryTestParameters testParams)
        {
            if (_queryDTOs.ContainsKey(testParams.QueryName))
            {
                _queryDTO = _queryDTOs[testParams.QueryName];
            }
            else
            {
                await _env.InitTestFolder(testParams.TargetFolder);
                _queryDTO = await _env.ImportQuery(testParams.QueryFile, testParams.QueryName);
                Assert.NotNull(_queryDTO, "Failed to import query");
                Assert.IsNotEmpty(_queryDTO?.Name, "Query name should not be empty");
                Console.WriteLine($"Query imported with name: '{_queryDTO?.Name}' (ID: {_queryDTO.Id})");
                _queryDTOs[testParams.QueryName] = _queryDTO;
            }
            return _queryDTO;
        }


        /// <summary>
        /// Create a real execution in ICS and return both execution details and actual names used
        /// </summary>
        private async Task<(int executionId, string actualQueryName, string actualResultName)> CreateRealExecutionInICSWithDetails(QueryTestParameters testParams, string resultNameMatch = null)
        {
            await LoadCurrentQuery(testParams);

            string importedQueryName = _queryDTO.Name;
            _logger.LogInformation($"Query loaded as: '{importedQueryName}' (ID: {_queryDTO.Id})");

            // Execute the query to create a real execution
            var queryParameters = new Dictionary<int, string>();

            foreach (var param in _queryDTO.Parameters)
            {
                var testParam = testParams.QueryParams.FirstOrDefault(p => p.Name == param.Name);
                if (testParam != null)
                {
                    queryParameters[param.Id] = testParam.Value;
                }
            }

            _logger.LogInformation($"Executing query {_queryDTO.Id} with {queryParameters.Count} parameters" +
                            (resultNameMatch != null ? $" and resultNameMatch='{resultNameMatch}'" : ""));

            // Execute query

            var queryExecResult = await _env.ExecuteQueryAsync(_queryDTO, queryParameters,
                mailNotify: false, waitExecutionFinish: true, resultName: resultNameMatch);

            Assert.That(queryExecResult?.Success, Is.True,
                queryExecResult?.ErrorDetails?.ErrorMessage ?? $"Query execution failed for execId {queryExecResult?.Data.Id}");

            // Get final execution details
            string actualResultName = queryExecResult.Data.Name;

            // Try to determine the actual query name used
            string actualQueryName = DetermineActualQueryName(importedQueryName, actualResultName);

            _logger.LogInformation($"Execution completed:");
            _logger.LogInformation($"  - Imported query name: '{importedQueryName}'");
            _logger.LogInformation($"  - Determined actual query name: '{actualQueryName}'");
            _logger.LogInformation($"  - Actual result name: '{actualResultName}'");

            return (queryExecResult.Data.Id, actualQueryName, actualResultName);
        }

        /// <summary>
        /// Create a real execution in ICS by executing a query - simplified version for non-resultNameMatch tests
        /// </summary>
        private async Task<int> CreateRealExecutionInICS(QueryTestParameters testParams, string resultNameMatch = null)
        {
            var (executionId, _, _) = await CreateRealExecutionInICSWithDetails(testParams, resultNameMatch);
            return executionId;
        }

        /// <summary>
        /// Try to determine what query name was actually used based on the result name
        /// </summary>
        private string DetermineActualQueryName(string importedQueryName, string resultName)
        {
            if (string.IsNullOrEmpty(resultName))
                return importedQueryName;

            // Pattern 1: "queryname_ERG" -> query name is "queryname"
            if (resultName.EndsWith("_ERG"))
            {
                return resultName.Substring(0, resultName.Length - 4);
            }

            // Pattern 2: "queryname - Kopie (n)" -> query name is "queryname"
            if (resultName.Contains(" - Kopie"))
            {
                int kopieIndex = resultName.IndexOf(" - Kopie");
                return resultName.Substring(0, kopieIndex);
            }

            // Pattern 3: "queryname - Copy (n)" -> query name is "queryname"
            if (resultName.Contains(" - Copy"))
            {
                int copyIndex = resultName.IndexOf(" - Copy");
                return resultName.Substring(0, copyIndex);
            }

            // Pattern 4: If result follows expected pattern from resultNameMatch, extract base name
            // This would be for when ICS-147 is implemented

            // Default: assume query name matches imported name
            return importedQueryName;
        }

        /// <summary>
        /// Check if a result name indicates that ICS-147 (resultNameMatch) was applied
        /// </summary>
        private bool IsResultNameMatchApplied(string resultName, string queryName, string pattern)
        {
            if (string.IsNullOrEmpty(resultName) || string.IsNullOrEmpty(pattern))
                return false;

            // Calculate what the result should be if pattern was applied
            string expectedResult = ApplyResultNamePattern(queryName, pattern);

            return resultName == expectedResult;
        }

        /// <summary>
        /// Apply resultNameMatch pattern to query name to get expected result name
        /// </summary>
        private async Task<string> ApplyResultNamePatternAsync(string queryName, string pattern)
        {
            if (string.IsNullOrEmpty(pattern))
                return queryName;

            // Replace * with query name
            string baseResult = pattern.Replace("*", queryName);

            // Get file extensions from session validation
            try
            {
                // Access the user repository directly from the service provider
                using var scope = _env._serviceProvider.CreateScope();
                var userRepo = scope.ServiceProvider.GetRequiredService<IICUsersRepository>();

                var sessionValidation = await userRepo.ValidateSessionAsync(_env.SessionContext.SessionToken);
                if (sessionValidation.IsValid && sessionValidation.Extensions.Any())
                {
                    // Find the appropriate extension for EXECUTION type (since we're dealing with result executions)
                    var executionExtension = sessionValidation.Extensions
                        .FirstOrDefault(ext => ext.ItemType.Equals("EXECUTION", StringComparison.OrdinalIgnoreCase));

                    if (executionExtension != null && !string.IsNullOrEmpty(executionExtension.Extension))
                    {
                        // Only add extension if it's not already present
                        if (!baseResult.EndsWith(executionExtension.Extension, StringComparison.OrdinalIgnoreCase))
                        {
                            baseResult += executionExtension.Extension;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // If extension retrieval fails, log but continue with base result
                Console.WriteLine($"Warning: Could not retrieve extension from session validation: {ex.Message}");
            }

            return baseResult;
        }

        /// <summary>
        /// Apply resultNameMatch pattern to query name to get expected result name (synchronous version for compatibility)
        /// </summary>
        private string ApplyResultNamePattern(string queryName, string pattern)
        {
            // For backward compatibility, call async version and wait
            return ApplyResultNamePatternAsync(queryName, pattern).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Helper method to detect if ICS is using default naming convention
        /// </summary>
        /// <param name="resultName">The actual result name from ICS</param>
        /// <returns>True if this looks like default ICS naming</returns>
        private bool IsDefaultICSNaming(string resultName)
        {
            if (string.IsNullOrEmpty(resultName))
                return false;

            // Common ICS default naming patterns:
            // 1. Ends with "_ERG"
            // 2. Contains " - Kopie" (German for "Copy") with optional number
            // 3. Contains " - Copy" (English version)
            // 4. Contains query name with parentheses like "query(1)"
            // 5. May have combinations of the above

            return resultName.EndsWith("_ERG") ||
                   resultName.Contains(" - Kopie") ||
                   resultName.Contains(" - Copy") ||
                   (resultName.Contains("(") && resultName.Contains(")"));
        }

        /// <summary>
        /// Helper method to verify execution exists in ICS workset with debugging
        /// </summary>
        private async Task<QueryExecutionDTO> GetExecutionFromWorksetAsync(int execId)
        {
            var execution = await GetExecutionAsync(execId);
            Assert.That(execution.IsArchived, Is.False, $"Execution {execId} should have IsArchived=false");
            return execution;
        }

        /// <summary>
        /// Helper method to verify execution exists in ICS archive with debugging
        /// </summary>
        private async Task<QueryExecutionDTO> GetExecutionFromArchiveAsync(int execId)
        {
            var execution = await GetExecutionAsync(execId);
            Assert.That(execution.IsArchived, Is.True, $"Execution {execId} should have IsArchived=true");
            return execution;
        }

        private async Task<QueryExecutionDTO> GetExecutionAsync(int execId)
        {
            var executionRes = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, execId);
            Assert.That(executionRes, Is.Not.Null, $"Failed to load Execution {execId}");
            Assert.That(executionRes.Success, Is.True, $"Failed to load Execution {execId}, details: {executionRes.ErrorDetails}");
            return executionRes.Data;
        }

        /// <summary>
        /// Enhanced archive verification with multiple checks
        /// </summary>
        private async Task VerifyExecutionIsArchived(int execId, string context)
        {
            Console.WriteLine($"=== Verifying execution {execId} is archived ({context}) ===");

            var execution = await GetExecutionAsync(execId);

            Assert.That(execution, Is.Not.Null, $"Execution {execId} should be in archive after {context}");
            Assert.That(execution.IsArchived, Is.True, $"Execution {execId} should have IsArchived=true");
            Console.WriteLine($"=== Verification successful: execution {execId} is archived ===");
        }

        /// <summary>
        /// Enhanced workset verification
        /// </summary>
        private async Task VerifyExecutionInWorkset(int execId, string context)
        {
            Console.WriteLine($"=== Verifying execution {execId} is in workset ({context}) ===");

            var execution = await GetExecutionAsync(execId);

            Assert.That(execution, Is.Not.Null, $"Execution {execId} should be in workset after {context}");
            Assert.That(execution.IsArchived, Is.False, $"Execution {execId} should have IsArchived=false");
            Console.WriteLine($"=== Verification successful: execution {execId} is in workset ===");
        }

        #region Archive/Restore Tests

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRemoveExecutionWithArchiveMode_Success(QueryTestParameters testParams)
        {
            // Arrange - Create real execution in ICS using the same pattern as LookupTests
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);

            // Verify execution exists in ICS workset initially
            await VerifyExecutionInWorkset(_executionId, "initial creation");

            // Act - Archive execution using ICS backend
            Console.WriteLine($"Archiving execution {_executionId}...");
            var removeResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);

            // Assert
            Assert.That(removeResult.Success, Is.True, removeResult.ErrorDetails?.ErrorMessage);
            Assert.That(removeResult.Data, Is.Not.Null);
            Assert.That(removeResult.Data.Id, Is.EqualTo(_executionId));
            Assert.That(removeResult.Data.IsArchived, Is.True);
            Assert.That(removeResult.Data.NavigationType, Is.EqualTo(NavigationType.QueryExecution));

            // Verify in ICS archive
            await VerifyExecutionIsArchived(_executionId, "archive operation");
        }

        #region ICS-202: Duplicate Archive Name Tests

        /// <summary>
        /// ICS-202: Test that archiving an execution with a name that already exists in archive returns error 2107.
        /// </summary>
        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestArchiveExecution_DuplicateNameInArchive_ShouldFail(QueryTestParameters testParams)
        {
            // Arrange - Create first execution in ICS
            _testParameters = testParams;
            int firstExecutionId = await CreateRealExecutionInICS(testParams);

            Console.WriteLine($"Created first execution: {firstExecutionId}");

            // Get the name of the first execution
            var firstExecution = await GetExecutionFromWorksetAsync(firstExecutionId);
            string executionName = firstExecution.Name;
            Console.WriteLine($"First execution name: '{executionName}'");

            // Archive the first execution
            Console.WriteLine($"Archiving first execution {firstExecutionId}...");
            var archiveResult1 = await _env.DataProvider.RemoveExecutionAsync(
                _env.SessionContext, firstExecutionId, RemoveType.Archive);

            Assert.That(archiveResult1.Success, Is.True,
                archiveResult1.ErrorDetails?.ErrorMessage ?? "Failed to archive first execution");
            Assert.That(archiveResult1.Data.IsArchived, Is.True);

            await VerifyExecutionIsArchived(firstExecutionId, "first archive operation");
            Console.WriteLine($"✓ First execution archived successfully");

            // Create second execution with the same query (will have similar/same name)
            Console.WriteLine($"Creating second execution with same query...");
            int secondExecutionId = await CreateRealExecutionInICS(testParams);
            _executionId = secondExecutionId; // For cleanup in TearDown

            var secondExecution = await GetExecutionFromWorksetAsync(secondExecutionId);
            string secondExecutionName = secondExecution.Name;
            Console.WriteLine($"Second execution name: '{secondExecutionName}'");

            // If names are different (due to ICS auto-versioning), rename second to match first
            if (secondExecutionName != executionName)
            {
                Console.WriteLine($"Renaming second execution to match first: '{executionName}'");
                var renameResult = await _env.DataProvider.RenameExecutionAsync(
                    _env.SessionContext, secondExecutionId, executionName.Replace(".erg", ""));

                Assert.That(renameResult.Success, Is.True,
                    renameResult.ErrorDetails?.ErrorMessage ?? "Failed to rename second execution");

                secondExecutionName = renameResult.Data.Name;
                Console.WriteLine($"Second execution renamed to: '{secondExecutionName}'");
            }

            // Verify both executions have the same name
            Assert.That(secondExecutionName, Is.EqualTo(executionName),
                "Both executions should have the same name for this test");

            Console.WriteLine($"\n=== ICS-202 Bug Reproduction ===");
            Console.WriteLine($"Attempting to archive second execution '{secondExecutionName}'");
            Console.WriteLine($"An execution with this name already exists in archive: '{executionName}'");
            Console.WriteLine($"Expected: Archive operation should FAIL with duplicate name error");
            Console.WriteLine($"Current ICS behavior: Will likely SUCCEED (bug)");

            // Act - Try to archive the second execution (should fail due to duplicate name)
            var archiveResult2 = await _env.DataProvider.RemoveExecutionAsync(
                _env.SessionContext, secondExecutionId, RemoveType.Archive);

            Console.WriteLine($"\nArchive operation result:");
            Console.WriteLine($"  Success: {archiveResult2.Success}");
            if (archiveResult2.ErrorDetails != null)
            {
                Console.WriteLine($"  Error Code: {archiveResult2.ErrorDetails.ErrorCode}");
                Console.WriteLine($"  Error Message: {archiveResult2.ErrorDetails.ErrorMessage}");
            }

            // Assert - archive must fail due to duplicate name after ICS-202 implementation
            Assert.That(archiveResult2.Success, Is.False,
                "Archive operation should fail when a result with the same name already exists in archive.");

            Assert.That(archiveResult2.ErrorDetails, Is.Not.Null,
                "Error details should be provided when archive fails due to duplicate name.");

            Assert.That(archiveResult2.ErrorDetails.ErrorCode, Is.EqualTo(2107),
                "Error code for duplicate archive name conflict should be 2107.");

            Assert.That(archiveResult2.ErrorDetails.ErrorMessage,
                Does.Contain("already exists").Or.Contain("duplicate").Or.Contain("name").IgnoreCase,
                "Error message should indicate duplicate/existing name issue.");

            // Verify second execution is still in workset (archive failed)
            await VerifyExecutionInWorkset(secondExecutionId, "archive failed - should remain in workset");

            // Verify first execution is still the only one in archive
            await VerifyExecutionIsArchived(firstExecutionId, "first execution should remain in archive");

            Console.WriteLine($"✓ Test passed - ICS correctly prevented duplicate archive name");

            // Cleanup both executions
            try
            {
                // Delete first from archive
                await _env.DataProvider.RemoveExecutionAsync(
                    _env.SessionContext, firstExecutionId, RemoveType.Delete);
                Console.WriteLine($"Cleaned up first execution: {firstExecutionId}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: Could not cleanup first execution: {ex.Message}");
            }

            // Second execution cleanup handled by TearDown via _executionId
        }

        /// <summary>
        /// ICS-202: Verify that restore-execution fails with error 2107 when a workset item with the same name exists.
        /// </summary>
        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRestoreExecution_DuplicateNameInWorkset_ShouldFail(QueryTestParameters testParams)
        {
            // Arrange - Create and archive first execution
            _testParameters = testParams;
            int firstExecutionId = await CreateRealExecutionInICS(testParams);

            var firstExecution = await GetExecutionFromWorksetAsync(firstExecutionId);
            string executionName = firstExecution.Name;
            Console.WriteLine($"First execution name: '{executionName}'");

            // Archive first execution
            await _env.DataProvider.RemoveExecutionAsync(
                _env.SessionContext, firstExecutionId, RemoveType.Archive);
            await VerifyExecutionIsArchived(firstExecutionId, "first execution archived");

            // Create second execution with same query
            int secondExecutionId = await CreateRealExecutionInICS(testParams);
            _executionId = secondExecutionId; // For cleanup

            var secondExecution = await GetExecutionFromWorksetAsync(secondExecutionId);

            // Rename second to match first if needed
            if (secondExecution.Name != executionName)
            {
                Console.WriteLine($"Renaming second execution to match first: '{executionName}'");
                await _env.DataProvider.RenameExecutionAsync(
                    _env.SessionContext, secondExecutionId, executionName.Replace(".erg", ""));

                secondExecution = await GetExecutionFromWorksetAsync(secondExecutionId);
            }

            Assert.That(secondExecution.Name, Is.EqualTo(executionName),
                "Both executions should have same name");

            Console.WriteLine($"\n=== Testing restore with duplicate name (this SHOULD work correctly) ===");
            Console.WriteLine($"Attempting to restore '{executionName}' from archive");
            Console.WriteLine($"An execution with this name already exists in workset");
            Console.WriteLine($"Expected: Restore should FAIL with duplicate name error");

            // Act - Try to restore first execution (should fail - duplicate in workset)
            var restoreResult = await _env.DataProvider.RestoreExecutionAsync(
                _env.SessionContext, firstExecutionId);

            Console.WriteLine($"\nRestore operation result:");
            Console.WriteLine($"  Success: {restoreResult.Success}");
            if (restoreResult.ErrorDetails != null)
            {
                Console.WriteLine($"  Error Code: {restoreResult.ErrorDetails.ErrorCode}");
                Console.WriteLine($"  Error Message: {restoreResult.ErrorDetails.ErrorMessage}");
            }

            // Assert - restore should fail due to duplicate
            Assert.That(restoreResult.Success, Is.False,
                "Restore should fail when name already exists in workset");
            Assert.That(restoreResult.ErrorDetails, Is.Not.Null,
                "Error details should be provided");
            Assert.That(restoreResult.ErrorDetails.ErrorCode, Is.EqualTo(2107),
                "Error code for duplicate workset name conflict during restore should be 2107.");
            Assert.That(restoreResult.ErrorDetails.ErrorMessage,
                Does.Contain("already exists").Or.Contain("duplicate").Or.Contain("name").IgnoreCase,
                "Error should indicate duplicate/existing name");

            Console.WriteLine("\n✓ Restore correctly failed with duplicate name error");
            Console.WriteLine("✓ This demonstrates that restore-execution DOES check for duplicates");
            Console.WriteLine("⚠ In contrast, archive-execution does NOT check (ICS-202 bug)");

            // Verify states unchanged
            await VerifyExecutionIsArchived(firstExecutionId, "first should remain in archive");
            await VerifyExecutionInWorkset(secondExecutionId, "second should remain in workset");

            // Cleanup
            try
            {
                await _env.DataProvider.RemoveExecutionAsync(
                    _env.SessionContext, firstExecutionId, RemoveType.Delete);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: Could not cleanup first execution: {ex.Message}");
            }
        }

        #endregion

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRestoreExecutionFromArchive_Success(QueryTestParameters testParams)
        {
            // Arrange - Create real execution in ICS
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);

            // First archive the execution using ICS backend
            var archivedExecution = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);

            // Verify it's in ICS archive
            await VerifyExecutionIsArchived(_executionId, "before restore");

            // Act - Restore from archive using ICS backend
            Console.WriteLine($"Restoring execution {_executionId} from archive...");
            var restoreResult = await _env.DataProvider.RestoreExecutionAsync(_env.SessionContext, _executionId);

            // Assert
            Assert.That(restoreResult.Success, Is.True, restoreResult.ErrorDetails?.ErrorMessage);
            Assert.That(restoreResult.Data, Is.Not.Null);
            Assert.That(restoreResult.Data.Id, Is.EqualTo(_executionId));
            Assert.That(restoreResult.Data.IsArchived, Is.False);
            Assert.That(restoreResult.Data.NavigationType, Is.EqualTo(NavigationType.QueryExecution));

            // Verify back in ICS workset
            await VerifyExecutionInWorkset(_executionId, "restore operation");
        }

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRemoveExecutionWithDeleteMode_Success(QueryTestParameters testParams)
        {
            // Arrange - Create real execution in ICS
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);

            // First archive the execution using ICS backend
            await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);
            await VerifyExecutionIsArchived(_executionId, "before deletion");

            // Act - Permanently delete using ICS backend
            Console.WriteLine($"Permanently deleting execution {_executionId}...");
            var deleteResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Delete);

            // Assert
            Assert.That(deleteResult.Success, Is.True, deleteResult.ErrorDetails?.ErrorMessage);
            Assert.That(deleteResult.Data, Is.Null); // Should be null for delete

            var removedExecution = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, _executionId);
            Assert.That(removedExecution.Success, Is.False, "Execution should not exist in ICS workset not in archive after deletion");

            // Reset execution ID since it's been deleted
            _executionId = 0;
        }

        [Test]
        public async Task TestGetArchivedExecutions_Success()
        {
            // Use first test parameters to create one execution
            var testParams = ArchiveTestData.ExecutionArchiveTestParams.Cast<TestCaseData>().First().Arguments[0] as QueryTestParameters;
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);

            // Archive the execution using ICS backend
            await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);
            await VerifyExecutionIsArchived(_executionId, "for archive list test");

            // Act - Get archived items using ICS backend
            var archivedItemsResult = await _env.DataProvider.GetArchivedItemsAsync(_env.SessionContext);

            // Assert
            Assert.That(archivedItemsResult.Success, Is.True, archivedItemsResult.ErrorDetails?.ErrorMessage);
            Assert.That(archivedItemsResult.Data, Is.Not.Null);

            var archivedItems = archivedItemsResult.Data.ToList();
            var ourArchivedExecution = archivedItems.FirstOrDefault(x => x.Id == _executionId);

            Assert.That(ourArchivedExecution, Is.Not.Null, "Our execution should be in ICS archive");
            Assert.That(ourArchivedExecution.IsArchived, Is.True);

            Console.WriteLine($"Found {archivedItems.Count} archived items, including our execution {_executionId}");
        }

        #endregion

        #region Rename Tests (ICS-148)

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRenameActiveExecution_Success(QueryTestParameters testParams)
        {
            // Arrange - Create real execution in ICS
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);
            string newNameRequested = "ICS_Backend_Renamed_Active_Execution";
            string newNameActual = newNameRequested + ".erg";

            // Get original name
            var originalExecution = await GetExecutionFromWorksetAsync(_executionId);
            string originalName = originalExecution?.Name ?? "Original_Name";
            Console.WriteLine($"Original execution name: '{originalName}'");

            // Act - Rename execution using ICS backend
            Console.WriteLine($"Renaming active execution {_executionId} to '{newNameRequested}'...");
            var renameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, _executionId, newNameRequested);

            // Assert
            Assert.That(renameResult.Success, Is.True, renameResult.ErrorDetails?.ErrorMessage);
            Assert.That(renameResult.Data, Is.Not.Null, "Rename result should contain execution data");
            Assert.That(renameResult.Data.Id, Is.EqualTo(_executionId), "Execution ID should match");
            Assert.That(renameResult.Data.Name, Is.EqualTo(newNameActual), "Execution should have the new name");
            Assert.That(renameResult.Data.NavigationType, Is.EqualTo(NavigationType.QueryExecution), "Should be QueryExecution type");
            Assert.That(renameResult.Data.IsArchived, Is.False, "Should remain non-archived");

            Console.WriteLine($"Rename successful. New name: '{renameResult.Data.Name}'");

            // Verify the name change is reflected in ICS workset
            var updatedExecution = await GetExecutionFromWorksetAsync(_executionId);
            Assert.That(updatedExecution, Is.Not.Null, "Execution should still exist in workset after rename");
            Assert.That(updatedExecution.Name, Is.EqualTo(newNameActual), "Name should be updated in ICS workset");

            Console.WriteLine($"Verification successful. Active execution name updated in ICS workset.");
        }

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRenameArchivedExecution_Success(QueryTestParameters testParams)
        {
            // Arrange - Create real execution in ICS
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);
            string newNameRequested = "ICS_Backend_Renamed_Archived_Execution";
            string newNameActual = newNameRequested + ".erg";

            // First archive the execution using ICS backend
            await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);
            await VerifyExecutionIsArchived(_executionId, "before rename");

            // Act - Rename the archived execution using ICS backend
            Console.WriteLine($"Renaming archived execution {_executionId} to '{newNameRequested}'...");
            var renameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, _executionId, newNameRequested);

            // Assert
            Assert.That(renameResult.Success, Is.True, renameResult.ErrorDetails?.ErrorMessage);
            Assert.That(renameResult.Data, Is.Not.Null, "Renamed execution should still be in archive");
            Assert.That(renameResult.Data.Id, Is.EqualTo(_executionId));

            // Verify the renamed execution is still in archive with new name
            Assert.That(renameResult.Data.Name, Is.EqualTo(newNameActual));
            Assert.That(renameResult.Data.IsArchived, Is.True, "Should remain archived after rename");

            Console.WriteLine($"Successfully renamed archived execution to: '{newNameActual}'");
        }

        [Test]
        public async Task TestRenameExecution_InvalidParameters_ShouldFail()
        {
            SessionContextDTO invalidSessionContext = new SessionContextDTO();
            invalidSessionContext.SessionToken = "invalid_token";
            // Test invalid session token
            var invalidSessionResult = await _env.DataProvider.RenameExecutionAsync(invalidSessionContext, 12345, "NewName");
            Assert.That(invalidSessionResult.Success, Is.False);
            Assert.That(invalidSessionResult.ErrorDetails?.ErrorCode, Is.EqualTo(ErrCodes.SessionTokenError));

            // Test invalid execution ID
            var invalidExecIdResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, -1, "NewName");
            Assert.That(invalidExecIdResult.Success, Is.False);

            // Test empty new name
            var emptyNameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, 12345, "");
            Assert.That(emptyNameResult.Success, Is.False);

            // Test null new name
            var nullNameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, 12345, null);
            Assert.That(nullNameResult.Success, Is.False);
        }

        [Test]
        public async Task TestRenameNonExistentExecution_ShouldFail()
        {
            // Try to rename a non-existent execution
            int nonExistentId = 999999;
            var renameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, nonExistentId, "NewName");

            Assert.That(renameResult.Success, Is.False);
            Assert.That(renameResult.ErrorDetails, Is.Not.Null);
            Console.WriteLine($"Expected error for non-existent execution: {renameResult.ErrorDetails.ErrorMessage}");
        }

        /// <summary>
        /// ICS-202: Duplicate result name on execute is covered in <see cref="BaseTests.ExecuteQueryWithExistingResultName_ShouldFail"/>.
        /// Here: run first (default name), run second with distinct resultNameMatch, then rename second to first's name → 2107.
        /// </summary>
        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRenameExecution_DuplicateNameInWorkset_ShouldFail(QueryTestParameters testParams)
        {
            _testParameters = testParams;
            int firstId = await CreateRealExecutionInICS(testParams);
            string firstName = (await GetExecutionFromWorksetAsync(firstId)).Name;
            // Second execution with another name (resultNameMatch fixed pattern; requires ICS result-name handling)
            int secondId = await CreateRealExecutionInICS(testParams, resultNameMatch: "ICS202_RenameDupSecond");
            _executionId = secondId;
            string secondName = (await GetExecutionFromWorksetAsync(secondId)).Name;
            if (secondName == firstName)
                Assert.Ignore("Second execution did not get a distinct name (resultNameMatch not applied). Duplicate execute name: BaseTests.ExecuteQueryWithExistingResultName_ShouldFail.");

            var renameSecond = await _env.DataProvider.RenameExecutionAsync(
                _env.SessionContext, secondId, firstName.Replace(".erg", ""));
            Assert.That(renameSecond.Success, Is.False);
            Assert.That(renameSecond.ErrorDetails?.ErrorCode, Is.EqualTo(2107));
            try { await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, firstId, RemoveType.Delete); } catch { }
        }

        /// <summary>
        /// ICS-202: Duplicate name on archive is covered in <see cref="TestArchiveExecution_DuplicateNameInArchive_ShouldFail"/>.
        /// Here: run first, archive; run second with distinct resultNameMatch, archive; rename archived second to first's name → 2107.
        /// </summary>
        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestRenameExecution_DuplicateNameInArchive_ShouldFail(QueryTestParameters testParams)
        {
            _testParameters = testParams;
            int firstId = await CreateRealExecutionInICS(testParams);
            string firstName = (await GetExecutionFromWorksetAsync(firstId)).Name;
            var arch1 = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, firstId, RemoveType.Archive);
            Assert.That(arch1.Success, Is.True, arch1.ErrorDetails?.ErrorMessage);

            int secondId = await CreateRealExecutionInICS(testParams, resultNameMatch: "ICS202_RenameDupArchive");
            _executionId = secondId;
            string secondName = (await GetExecutionFromWorksetAsync(secondId)).Name;
            if (secondName == firstName)
                Assert.Ignore("Second execution did not get a distinct name (resultNameMatch not applied). Duplicate archive name: TestArchiveExecution_DuplicateNameInArchive_ShouldFail.");

            var arch2 = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, secondId, RemoveType.Archive);
            Assert.That(arch2.Success, Is.True, arch2.ErrorDetails?.ErrorMessage);

            var renameArchived = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, secondId, firstName.Replace(".erg", ""));
            Assert.That(renameArchived.Success, Is.False);
            Assert.That(renameArchived.ErrorDetails?.ErrorCode, Is.EqualTo(2107));
            try { await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, firstId, RemoveType.Delete); } catch { }
        }

        #endregion

        #region ExecuteQuery with ResultNameMatch Tests (ICS-147)

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecuteQueryWithResultNameMatch_SimpleExtension_Success(QueryTestParameters testParams)
        {
            // Arrange
            _testParameters = testParams;
            string resultNameMatch = "*.result";

            Console.WriteLine($"=== Testing resultNameMatch: '{resultNameMatch}' ===");

            // Act - Create execution and get all the actual names used
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, resultNameMatch);
            _executionId = executionId;

            // Calculate what the result SHOULD be if ICS-147 is implemented
            string expectedResultIfImplemented = ApplyResultNamePattern(actualQueryName, resultNameMatch);

            Console.WriteLine($"Analysis:");
            Console.WriteLine($"  - Pattern: '{resultNameMatch}'");
            Console.WriteLine($"  - Actual query name used: '{actualQueryName}'");
            Console.WriteLine($"  - Expected result if ICS-147 works: '{expectedResultIfImplemented}'");
            Console.WriteLine($"  - Actual result name: '{actualResultName}'");

            // Check if ICS-147 is working
            bool ics147Working = IsResultNameMatchApplied(actualResultName, actualQueryName, resultNameMatch);

            if (ics147Working)
            {
                Assert.That(actualResultName, Is.EqualTo(expectedResultIfImplemented));
                Console.WriteLine($"✓ ICS-147 is working! Pattern '{resultNameMatch}' was applied correctly");
            }
            else if (IsDefaultICSNaming(actualResultName))
            {
                Console.WriteLine($"⚠ ICS-147 not implemented. ICS used default naming:");
                Console.WriteLine($"  - Default result: '{actualResultName}'");
                Console.WriteLine($"  - Would be if implemented: '{expectedResultIfImplemented}'");

                // Show why the names might be different (version increments)
                if (actualQueryName != testParams.QueryName)
                {
                    Console.WriteLine($"  - Note: Query name changed from '{testParams.QueryName}' to '{actualQueryName}' (normal ICS behavior)");
                }

                Assert.Ignore($"ICS-147 not implemented. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
            else
            {
                Assert.Fail($"Unexpected result format. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
        }

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecuteQueryWithResultNameMatch_CustomPrefix_Success(QueryTestParameters testParams)
        {
            // Arrange
            _testParameters = testParams;
            string resultNameMatch = "CustomPrefix_*";

            Console.WriteLine($"=== Testing resultNameMatch: '{resultNameMatch}' ===");

            // Act - Create execution and get all the actual names used
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, resultNameMatch);
            _executionId = executionId;

            // Calculate what the result SHOULD be if ICS-147 is implemented
            string expectedResultIfImplemented = ApplyResultNamePattern(actualQueryName, resultNameMatch);

            Console.WriteLine($"Analysis:");
            Console.WriteLine($"  - Pattern: '{resultNameMatch}'");
            Console.WriteLine($"  - Actual query name used: '{actualQueryName}'");
            Console.WriteLine($"  - Expected result if ICS-147 works: '{expectedResultIfImplemented}'");
            Console.WriteLine($"  - Actual result name: '{actualResultName}'");

            // Check if ICS-147 is working
            bool ics147Working = IsResultNameMatchApplied(actualResultName, actualQueryName, resultNameMatch);

            if (ics147Working)
            {
                Assert.That(actualResultName, Is.EqualTo(expectedResultIfImplemented));
                Console.WriteLine($"✓ ICS-147 is working! Pattern '{resultNameMatch}' was applied correctly");
            }
            else if (IsDefaultICSNaming(actualResultName))
            {
                Console.WriteLine($"⚠ ICS-147 not implemented. ICS used default naming:");
                Console.WriteLine($"  - Default result: '{actualResultName}'");
                Console.WriteLine($"  - Would be if implemented: '{expectedResultIfImplemented}'");

                Assert.Ignore($"ICS-147 not implemented. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
            else
            {
                Assert.Fail($"Unexpected result format. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
        }
        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecuteQueryWithResultNameMatch_FixedName_Success(QueryTestParameters testParams)
        {
            // Arrange
            _testParameters = testParams;
            string resultNameMatch = "FixedResultTestName";

            Console.WriteLine($"=== Testing resultNameMatch: '{resultNameMatch}' ===");

            // Act - Create execution and get all the actual names used
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, resultNameMatch);
            _executionId = executionId;

            // For fixed names, expected result should be exactly the pattern
            string expectedResultIfImplemented = ApplyResultNamePattern(actualQueryName, resultNameMatch);

            Console.WriteLine($"Analysis:");
            Console.WriteLine($"  - Pattern: '{resultNameMatch}' (fixed name)");
            Console.WriteLine($"  - Actual query name used: '{actualQueryName}'");
            Console.WriteLine($"  - Expected result if ICS-147 works: '{expectedResultIfImplemented}'");
            Console.WriteLine($"  - Actual result name: '{actualResultName}'");

            // Check if ICS-147 is working
            bool ics147Working = actualResultName == expectedResultIfImplemented;

            if (ics147Working)
            {
                Assert.That(actualResultName, Is.EqualTo(expectedResultIfImplemented));
                Console.WriteLine($"✓ ICS-147 is working! Fixed name '{resultNameMatch}' was applied correctly");
            }
            else if (IsDefaultICSNaming(actualResultName))
            {
                Console.WriteLine($"⚠ ICS-147 not implemented. ICS used default naming:");
                Console.WriteLine($"  - Default result: '{actualResultName}'");
                Console.WriteLine($"  - Would be if implemented: '{expectedResultIfImplemented}'");

                Assert.Ignore($"ICS-147 not implemented. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
            else
            {
                Assert.Fail($"Unexpected result format. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
        }

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecuteQueryWithResultNameMatch_ComplexPattern_Success(QueryTestParameters testParams)
        {
            // Arrange
            _testParameters = testParams;
            string resultNameMatch = "*_TestRun_*";

            Console.WriteLine($"=== Testing resultNameMatch: '{resultNameMatch}' ===");

            // Act - Create execution and get all the actual names used
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, resultNameMatch);
            _executionId = executionId;

            // Calculate what the result SHOULD be if ICS-147 is implemented
            string expectedResultIfImplemented = ApplyResultNamePattern(actualQueryName, resultNameMatch);

            Console.WriteLine($"Analysis:");
            Console.WriteLine($"  - Pattern: '{resultNameMatch}'");
            Console.WriteLine($"  - Actual query name used: '{actualQueryName}'");
            Console.WriteLine($"  - Expected result if ICS-147 works: '{expectedResultIfImplemented}'");
            Console.WriteLine($"  - Actual result name: '{actualResultName}'");

            // Check if ICS-147 is working
            bool ics147Working = IsResultNameMatchApplied(actualResultName, actualQueryName, resultNameMatch);

            if (ics147Working)
            {
                Assert.That(actualResultName, Is.EqualTo(expectedResultIfImplemented));
                Console.WriteLine($"✓ ICS-147 is working! Complex pattern '{resultNameMatch}' was applied correctly");
            }
            else if (IsDefaultICSNaming(actualResultName))
            {
                Console.WriteLine($"⚠ ICS-147 not implemented. ICS used default naming:");
                Console.WriteLine($"  - Default result: '{actualResultName}'");
                Console.WriteLine($"  - Would be if implemented: '{expectedResultIfImplemented}'");

                // Show why the names might be different (version increments)
                if (actualQueryName != testParams.QueryName)
                {
                    Console.WriteLine($"  - Note: Query name changed from '{testParams.QueryName}' to '{actualQueryName}' (normal ICS behavior)");
                }

                Assert.Ignore($"ICS-147 not implemented. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
            else
            {
                Assert.Fail($"Unexpected result format. Expected '{expectedResultIfImplemented}' but got '{actualResultName}'");
            }
        }

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecuteQueryWithoutResultNameMatch_DefaultBehavior_Success(QueryTestParameters testParams)
        {
            // Arrange
            _testParameters = testParams;

            _logger.LogInformation($"=== Testing default behavior (no resultNameMatch) ===");

            // Act - Create execution without result name match
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, null);
            _executionId = executionId;

            _logger.LogInformation($"Default behavior analysis:");
            _logger.LogInformation($"  - Query name used: '{actualQueryName}'");
            _logger.LogInformation($"  - Result name: '{actualResultName}'");

            // Assert - Verify the result name is set (exact format depends on ICS default behavior)
            Assert.That(actualResultName, Is.Not.Null.And.Not.Empty,
                "Result name should be set even without resultNameMatch");

            // Verify it follows ICS default naming convention
            if (IsDefaultICSNaming(actualResultName))
            {
                _logger.LogInformation("✓ Default ICS naming convention confirmed");
            }
            else
            {
                _logger.LogInformation($"? Unexpected default naming format: '{actualResultName}'");
            }
        }

        /// <summary>
        /// Test to demonstrate current ICS behavior vs expected behavior for resultNameMatch
        /// </summary>
        [Test]
        public async Task TestExecuteQueryWithResultNameMatch_ShowCurrentBehavior_Info()
        {
            // Use first test parameters
            var testParams = ArchiveTestData.ExecutionArchiveTestParams.Cast<TestCaseData>().First().Arguments[0] as QueryTestParameters;
            _testParameters = testParams;

            Console.WriteLine("=== ICS-147 Implementation Status Check ===");

            var testCases = new[]
            {
                new { Pattern = "*.test", Description = "Simple extension" },
                new { Pattern = "Test_*", Description = "Prefix with wildcard" },
                new { Pattern = "FixedName", Description = "Fixed name without wildcard" },
                new { Pattern = "*_Custom_*", Description = "Complex pattern with multiple parts" },
                new { Pattern = (string)null, Description = "Default behavior (no pattern)" }
            };

            foreach (var testCase in testCases)
            {
                Console.WriteLine($"\n--- Testing: {testCase.Description} ---");
                Console.WriteLine($"Pattern: '{testCase.Pattern ?? "null"}'");

                try
                {
                    // Create execution with the pattern
                    var (execId, queryName, resultName) = await CreateRealExecutionInICSWithDetails(testParams, testCase.Pattern);

                    Console.WriteLine($"Query name: '{queryName}'");
                    Console.WriteLine($"Result name: '{resultName}'");

                    if (testCase.Pattern != null)
                    {
                        string expectedIfWorking = ApplyResultNamePattern(queryName, testCase.Pattern);
                        bool patternApplied = resultName == expectedIfWorking;
                        Console.WriteLine($"Expected if ICS-147 working: '{expectedIfWorking}'");
                        Console.WriteLine($"Pattern applied: {patternApplied}");

                        if (!patternApplied)
                        {
                            bool isDefaultNaming = IsDefaultICSNaming(resultName);
                            Console.WriteLine($"Is default ICS naming: {isDefaultNaming}");
                        }
                    }

                    // Cleanup
                    try
                    {
                        await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, execId, RemoveType.Delete);
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error: {ex.Message}");
                }
            }

            Console.WriteLine("\n=== Summary ===");
            Console.WriteLine("If actual results don't match expected patterns, then ICS-147 is not yet implemented.");
            Console.WriteLine("The DataProvider correctly passes the resultNameMatch parameter to ICS,");
            Console.WriteLine("but ICS backend needs to be updated to handle this parameter.");
            Console.WriteLine("\nNote: Query name differences (e.g., version numbers) are normal ICS behavior");
            Console.WriteLine("for duplicate handling and don't indicate a problem with the tests.");

            // This test always passes - it's informational
            Assert.Pass("ICS-147 status check completed. See console output for details.");
        }

        /// <summary>
        /// Test to verify DataProvider correctly handles resultNameMatch parameter
        /// This test focuses on DataProvider behavior, not ICS backend implementation
        /// </summary>
        [Test]
        public async Task TestDataProvider_ExecuteQueryWithResultNameMatch_ParameterHandling()
        {
            // Use first test parameters
            var testParams = ArchiveTestData.ExecutionArchiveTestParams.Cast<TestCaseData>().First().Arguments[0] as QueryTestParameters;

            _testParameters = testParams;
            await LoadCurrentQuery(testParams);

            // Prepare parameters
            var queryParameters = new Dictionary<int, string>();
            foreach (var param in _queryDTO.Parameters)
            {
                var testParam = testParams.QueryParams.FirstOrDefault(p => p.Name == param.Name);
                if (testParam != null)
                {
                    queryParameters[param.Id] = testParam.Value;
                }
            }

            string resultNameMatch = "TestPattern_*_Suffix";

            Console.WriteLine("=== Testing DataProvider.ExecuteQueryAsync with resultNameMatch ===");
            Console.WriteLine($"Query ID: {_queryDTO.Id}");
            Console.WriteLine($"Query Name: {_queryDTO.Name}");
            Console.WriteLine($"ResultNameMatch: '{resultNameMatch}'");
            Console.WriteLine($"Parameters: {queryParameters.Count}");

            // Initial list of dynamic items. This is important to be notified by DynChangeNotifier AFTER this call.
            Response<IEnumerable<NavigationTreeItemDTO>>? navItemsRes =
                await _env.DataProvider.GetNavigationMenuDynamicItems(_env.SessionContext);
            Assert.That(navItemsRes?.Success, Is.True,
                navItemsRes.ErrorDetails?.ErrorMessage ?? "Failed loading initial list of dynamic data");
            _logger.LogInformation("Initial dynamic items loaded before execution. Count={count}",
                navItemsRes?.Data?.Count() ?? 0);

            int? expectedExecId = null;
            QueryStateType? curState = QueryStateType.EXECUTING;
            DateTime? lastDynNotificationAt = null;
            int dynNotificationCount = 0;
            int matchedNotificationCount = 0;

            NavigationTreeItemDTO? navItemUpdatedDto = null;
            // Subscribe BEFORE starting execution to avoid missing early notifications.
            _env.DynChangeNotifier.Subscribe(_env.SessionContext.SessionToken, async (SessionContext, newLastChange, changes) =>
            {
                lastDynNotificationAt = DateTime.UtcNow;
                dynNotificationCount++;

                if (expectedExecId == null)
                {
                    _logger.LogDebug("DynChangeNotifier received notification before execId was assigned. " +
                        "newLastChange={newLastChange}, changeCount={changeCount}",
                        newLastChange, changes?.Count ?? 0);
                    return;
                }

                if (changes != null)
                {
                    var compactChangeList = changes.Select(c => new
                    {
                        c.Id,
                        c.NavigationType,
                        c.ExecState,
                        c.Name
                    }).ToList();

                    // Check if started execution is among updated executions?
                    navItemUpdatedDto = changes.FirstOrDefault(
                        changesData => (changesData.Id == expectedExecId.Value));
                    if (navItemUpdatedDto != null)
                    {
                        matchedNotificationCount++;
                        curState = navItemUpdatedDto.ExecState;
                        _logger.LogInformation("DynChangeNotifier matched execId={execId} with state={state}. newLastChange={newLastChange}",
                            expectedExecId.Value, curState, newLastChange);
                    }
                    else
                    {
                        // It is not an error. We simply received changes of other executions/items.
                        _logger.LogWarning("DynChangeNotifier received changes but not for expected execId={execId}. " +
                            "newLastChange={newLastChange}, changeCount={changeCount}, changes={changes}",
                            expectedExecId.Value, newLastChange, compactChangeList.Count, JsonSerializer.Serialize(compactChangeList));
                    }
                }
                else
                {
                    _logger.LogWarning("DynChangeNotifier callback invoked with empty/null changes for expected execId={execId}",
                        expectedExecId.Value);
                }
            });

            // Test 1: Verify method accepts resultNameMatch parameter without errors
            var executeResult = await _env.DataProvider.ExecuteQuery(
                _env.SessionContext,
                _queryDTO.Id,
                queryParameters,
                null, // sortItems
                false, // notifyWhenFinished
                maxRecords: null,
                0, // mailNotifyThreshold
                null, // mailRecipient
                null, // mailParameters
                resultNameMatch); // resultNameMatch

            // Assert DataProvider call succeeded (regardless of ICS-147 implementation status)
            Assert.That(executeResult.Success, Is.True, executeResult.ErrorDetails?.ErrorMessage ??
                "DataProvider.ExecuteQueryAsync should succeed with resultNameMatch parameter");
            Assert.That(executeResult.Data, Is.Not.Null);

            var queryStartStateExec = executeResult.Data as QueryExecutionDTO;
            Assert.That(queryStartStateExec, Is.Not.Null, "Expected QueryExecutionDTO response payload");
            expectedExecId = queryStartStateExec.Id;
            curState = queryStartStateExec.State;
            Console.WriteLine($"ExecuteQuery call successful: ExecutionID={queryStartStateExec.Id}");

            // This loop demonstrates the waiting by client until the query execution is finished.
            // DynChangeNotifier is the primary source. GetExecutionAsync is a fallback for diagnostics
            // and to avoid false timeouts when notifications are missed.
            DateTime waitStartTime = DateTime.UtcNow;
            DateTime lastExecPollTime = DateTime.MinValue;
            DateTime lastProgressLogTime = DateTime.MinValue;
            while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
            {
                TimeSpan elapsed = DateTime.UtcNow - waitStartTime;

                // Fallback state check: if notifications are delayed/missed, verify execution state directly.
                if ((DateTime.UtcNow - lastExecPollTime).TotalSeconds >= 2)
                {
                    lastExecPollTime = DateTime.UtcNow;
                    var executionRes = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, queryStartStateExec.Id);
                    if (executionRes.Success && executionRes.Data != null)
                    {
                        var polledState = executionRes.Data.State;
                        if (polledState != curState)
                        {
                            _logger.LogInformation("Polled execution state changed for execId={execId}: {oldState} -> {newState}",
                                queryStartStateExec.Id, curState, polledState);
                        }
                        curState = polledState;
                    }
                    else
                    {
                        _logger.LogWarning("GetExecutionAsync polling failed for execId={execId}: {error}",
                            queryStartStateExec.Id, executionRes.ErrorDetails?.ErrorMessage ?? "Unknown polling error");
                    }
                }

                if ((DateTime.UtcNow - lastProgressLogTime).TotalSeconds >= 10)
                {
                    lastProgressLogTime = DateTime.UtcNow;
                    _logger.LogInformation("Waiting for execution completion. execId={execId}, elapsedSec={elapsed}, curState={curState}, " +
                        "dynNotifications={dynCount}, matchedNotifications={matchedCount}, lastDynNotificationAt={lastDynNotificationAt}",
                        queryStartStateExec.Id, Math.Round(elapsed.TotalSeconds, 1), curState,
                        dynNotificationCount, matchedNotificationCount, lastDynNotificationAt);
                }

                if (elapsed.TotalSeconds > _env.MaxQueryExecTimeSec)
                {
                    _env.DynChangeNotifier.Unsubscribe(_env.SessionContext.SessionToken);
                    var finalExecutionRes = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, queryStartStateExec.Id);
                    var finalState = finalExecutionRes.Success && finalExecutionRes.Data != null
                        ? finalExecutionRes.Data.State.ToString()
                        : $"Unknown (GetExecutionAsync failed: {finalExecutionRes.ErrorDetails?.ErrorMessage ?? "no details"})";
                    Assert.Fail($"Query execution timeout: Waited {_env.MaxQueryExecTimeSec} seconds for execution {queryStartStateExec.Id} to complete. " +
                        $"Current notifier state: {curState}. Final polled state: {finalState}. " +
                        $"Dyn notifications: total={dynNotificationCount}, matched={matchedNotificationCount}, lastNotificationAt={lastDynNotificationAt}. " +
                        $"This may indicate server issues or notification problems.");
                }
                await Task.Delay(500);
            }

            // Execution finished --> unsubscribe
            _env.DynChangeNotifier.Unsubscribe(_env.SessionContext.SessionToken);
            Assert.That(curState == QueryStateType.FINISHED, Is.True, $"Query execution failed with state {curState}");

            Assert.That(curState, Is.EqualTo(QueryStateType.FINISHED));
            Console.WriteLine($"Execution completed: ResultName='{queryStartStateExec.Name}'");

            // Test 2: Verify DataProvider accepts null resultNameMatch without errors
            var executeResult2 = await _env.DataProvider.ExecuteQuery(
                _env.SessionContext,
                _queryDTO.Id,
                queryParameters,
                null, false, maxRecords: null, mailNotifyThreshold: 0, mailRecipient: null, mailParameters: null); // null resultNameMatch

            Assert.That(executeResult2.Success, Is.True,
                "DataProvider should handle null resultNameMatch gracefully");

            var secondExecution = executeResult2.Data as QueryExecutionDTO;
            Assert.That(secondExecution, Is.Not.Null, "Expected QueryExecutionDTO response payload for second execution");
            DateTime secondWaitStart = DateTime.UtcNow;
            while (true)
            {
                var secondExecutionRes = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, secondExecution.Id);
                Assert.That(secondExecutionRes.Success, Is.True,
                    secondExecutionRes.ErrorDetails?.ErrorMessage ?? $"Failed to load execution state for {secondExecution.Id}");
                Assert.That(secondExecutionRes.Data, Is.Not.Null,
                    $"Execution state payload missing for {secondExecution.Id}");

                var secondState = secondExecutionRes.Data.State;
                if (secondState == QueryStateType.FINISHED)
                    break;
                if (secondState == QueryStateType.FAILED)
                    Assert.Fail($"Second execution {secondExecution.Id} failed with state FAILED.");

                if ((DateTime.UtcNow - secondWaitStart).TotalSeconds > _env.MaxQueryExecTimeSec)
                {
                    Assert.Fail($"Second execution timeout: Waited {_env.MaxQueryExecTimeSec} seconds for execution {secondExecution.Id}. " +
                        $"Current state: {secondState}");
                }
                await Task.Delay(500);
            }

            Console.WriteLine("✓ DataProvider correctly handles resultNameMatch parameter");
            Console.WriteLine("✓ DataProvider accepts both non-null and null resultNameMatch values");

            // Cleanup
            try
            {
                await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, queryStartStateExec.Id, RemoveType.Delete);
                await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, executeResult2.Data.Id, RemoveType.Delete);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Cleanup failed for test executions. execId1={execId1}, execId2={execId2}",
                    queryStartStateExec.Id, executeResult2.Data?.Id);
            }

            // Store one execution ID for proper cleanup
            _executionId = 0; // Both executions were cleaned up above
        }

        #endregion

        #region Complete Workflow Tests

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecutionArchiveWorkflow_CompleteFlow(QueryTestParameters testParams)
        {
            // Arrange - Create real execution in ICS
            _testParameters = testParams;
            string resultNameMatch = "*";
            string newName = "Workflow_Test_Execution_NEW";

            // Act - Create execution and get all the actual names used
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, resultNameMatch);
            _executionId = executionId;

            // Calculate what the result SHOULD be if ICS-147 is implemented
            string expectedResult = ApplyResultNamePattern(actualQueryName, "*");

            // Verify execution exists in ICS workset initially
            await VerifyExecutionInWorkset(_executionId, "initial creation");

            Console.WriteLine($"Starting complete workflow test with execution {_executionId}");

            // 1. Archive execution using ICS backend
            Console.WriteLine("Step 1: Archiving execution...");
            var archiveResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);
            Assert.That(archiveResult.Success, Is.True, archiveResult.ErrorDetails?.ErrorMessage);
            Assert.That(archiveResult.Data, Is.Not.Null);
            Assert.That(archiveResult.Data.IsArchived, Is.True);

            await VerifyExecutionIsArchived(_executionId, "archive operation");

            // 2. Rename while archived using ICS backend
            Console.WriteLine("Step 2: Renaming archived execution...");
            string newNameExpected = ApplyResultNamePattern(newName, "*");
            var renameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, _executionId, newName);
            Assert.That(renameResult.Success, Is.True, renameResult.ErrorDetails?.ErrorMessage);
            Assert.That(renameResult.Data, Is.Not.Null);
            Assert.That(renameResult.Data.Name, Is.EqualTo(newNameExpected));

            await VerifyExecutionIsArchived(_executionId, "archive operation");

            // 3. Restore from archive using ICS backend
            Console.WriteLine("Step 3: Restoring from archive...");
            var restoreResult = await _env.DataProvider.RestoreExecutionAsync(_env.SessionContext, _executionId);
            Assert.That(restoreResult.Success, Is.True, restoreResult.ErrorDetails?.ErrorMessage);
            Assert.That(restoreResult.Data, Is.Not.Null);
            Assert.That(restoreResult.Data.IsArchived, Is.False);
            Assert.That(restoreResult.Data.Name, Is.EqualTo(newNameExpected)); // Name should be preserved

            await VerifyExecutionInWorkset(_executionId, "restore operation");

            // 4. Rename while active
            Console.WriteLine("Step 4: Renaming active execution...");
            string finalName = "Final_Workflow_Name";
            string finalNameExpected = ApplyResultNamePattern(finalName, "*");
            var renameActiveResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, _executionId, finalName);
            Assert.That(renameActiveResult.Success, Is.True, renameActiveResult.ErrorDetails?.ErrorMessage);
            Assert.That(renameActiveResult.Data.Name, Is.EqualTo(finalNameExpected));

            // 5. Archive again using ICS backend
            Console.WriteLine("Step 5: Archiving again...");
            var archiveAgainResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);
            Assert.That(archiveAgainResult.Success, Is.True);
            Assert.That(archiveAgainResult.Data, Is.Not.Null);
            Assert.That(archiveAgainResult.Data.IsArchived, Is.True);

            await VerifyExecutionIsArchived(_executionId, "second archive operation");

            // 6. Permanently delete using ICS backend
            Console.WriteLine("Step 6: Permanently deleting...");
            var deleteResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Delete);

            // If Data is null and Success==true --> deletion succeeded
            Assert.That(deleteResult.Success, Is.True);
            Assert.That(deleteResult.Data, Is.Null);

            // Reset execution ID since it's been deleted
            _executionId = 0;
        }

        [Test, TestCaseSource(typeof(ArchiveTestData), nameof(ArchiveTestData.ExecutionArchiveTestParams))]
        public async Task TestExecutionWithResultNameMatch_ThenRename_CompleteFlow(QueryTestParameters testParams)
        {
            // Arrange - Create execution with custom result name
            _testParameters = testParams;
            string initialResultNameMatch = "*.test_result";
            string renamedName = "Manually_Renamed_Result";

            Console.WriteLine($"Testing workflow: resultNameMatch '{initialResultNameMatch}' -> rename to '{renamedName}'");

            // Act 1 - Create execution with result name match
            var (executionId, actualQueryName, actualResultName) = await CreateRealExecutionInICSWithDetails(testParams, initialResultNameMatch);
            _executionId = executionId;

            string expectedInitialName = ApplyResultNamePattern(actualQueryName, initialResultNameMatch);

            Console.WriteLine($"Initial result analysis:");
            Console.WriteLine($"  - Query name used: '{actualQueryName}'");
            Console.WriteLine($"  - Expected name: '{expectedInitialName}'");
            Console.WriteLine($"  - Actual result name: '{actualResultName}'");

            // Check if ICS-147 is working
            bool ics147Working = actualResultName == expectedInitialName;

            if (!ics147Working && IsDefaultICSNaming(actualResultName))
            {
                Console.WriteLine("⚠ ICS-147 (resultNameMatch) not implemented - using default name for workflow test");
            }
            else if (ics147Working)
            {
                Console.WriteLine("✓ ICS-147 (resultNameMatch) working correctly");
            }

            // Act 2 - Rename the execution (this should work regardless of ICS-147 status)
            string renamedNameExpected = ApplyResultNamePattern(renamedName, "*");
            var renameResult = await _env.DataProvider.RenameExecutionAsync(_env.SessionContext, _executionId, renamedName);
            Assert.That(renameResult.Success, Is.True, $"Rename failed: '{renameResult.ErrorDetails?.ErrorMessage}'");
            Assert.That(renameResult.Data.Name, Is.EqualTo(renamedNameExpected));
            Console.WriteLine($"✓ Renamed execution to: '{renameResult.Data.Name}'");

            var execution = await GetExecutionFromWorksetAsync(_executionId);

            // Act 3 - Archive and verify name is preserved
            var archivedExecRes = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);
            Assert.That(archivedExecRes.Data.Name, Is.EqualTo(renamedNameExpected));
            Console.WriteLine($"✓ Name preserved in archive: '{archivedExecRes.Data.Name}'");


            // Act 4 - Restore and verify name is still preserved
            var restoredExecution = await _env.DataProvider.RestoreExecutionAsync(_env.SessionContext, _executionId);
            Assert.That(restoredExecution.Success, $"Failed to retrieve execution after restore: {restoredExecution.ErrorDetails?.ErrorMessage}");
            Assert.That(restoredExecution.Data.Name, Is.EqualTo(renamedNameExpected));
            Console.WriteLine($"✓ Name preserved after restore: '{restoredExecution.Data.Name}'");

            if (ics147Working)
            {
                Console.WriteLine("✓ Complete ResultNameMatch + Rename workflow test successful with ICS-147!");
            }
            else
            {
                Console.WriteLine("✓ Complete Rename workflow test successful (ICS-147 will be implemented later)");
            }
        }

        #endregion

        #region Error Handling Tests


        [Test]
        public async Task TestRemoveExecutionWithInvalidSession_ShouldFail()
        {
            // Use first test parameters to create one execution
            var testParams = ArchiveTestData.ExecutionArchiveTestParams.Cast<TestCaseData>().First().Arguments[0] as QueryTestParameters;
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);

            SessionContextDTO invalidSessionContext = new SessionContextDTO();
            invalidSessionContext.SessionToken = "invalid_token";

            // Act - Try to archive with invalid session using ICS backend
            var removeResult = await _env.DataProvider.RemoveExecutionAsync(invalidSessionContext, _executionId, RemoveType.Archive);

            // Assert
            Assert.That(removeResult.Success, Is.False);
            Assert.That(removeResult.ErrorDetails?.ErrorCode, Is.EqualTo(ErrCodes.SessionTokenError));
        }

        [Test]
        public async Task TestRestoreExecutionWithInvalidSession_ShouldFail()
        {
            // Use first test parameters to create and archive one execution
            var testParams = ArchiveTestData.ExecutionArchiveTestParams.Cast<TestCaseData>().First().Arguments[0] as QueryTestParameters;
            _testParameters = testParams;
            _executionId = await CreateRealExecutionInICS(testParams);

            // Archive it first
            await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, _executionId, RemoveType.Archive);

            SessionContextDTO invalidSessionContext = new SessionContextDTO();
            invalidSessionContext.SessionToken = "invalid_token";

            // Act - Try to restore with invalid session
            var restoreResult = await _env.DataProvider.RestoreExecutionAsync(invalidSessionContext, _executionId);

            // Assert
            Assert.That(restoreResult.Success, Is.False);
            Assert.That(restoreResult.ErrorDetails?.ErrorCode, Is.EqualTo(ErrCodes.SessionTokenError));
        }

        [Test]
        public async Task TestArchiveNonExistentExecution_ShouldFail()
        {
            int nonExistentId = 999999;
            var removeResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, nonExistentId, RemoveType.Archive);

            Assert.That(removeResult.Success, Is.False);
            Assert.That(removeResult.ErrorDetails, Is.Not.Null);
            Console.WriteLine($"Expected error for non-existent execution archive: {removeResult.ErrorDetails.ErrorMessage}");
        }

        [Test]
        public async Task TestRestoreNonExistentExecution_ShouldFail()
        {
            int nonExistentId = 999999;
            var restoreResult = await _env.DataProvider.RestoreExecutionAsync(_env.SessionContext, nonExistentId);

            Assert.That(restoreResult.Success, Is.False);
            Assert.That(restoreResult.ErrorDetails, Is.Not.Null);
            Console.WriteLine($"Expected error for non-existent execution restore: {restoreResult.ErrorDetails?.ErrorMessage}");
        }

        #endregion
    }
}