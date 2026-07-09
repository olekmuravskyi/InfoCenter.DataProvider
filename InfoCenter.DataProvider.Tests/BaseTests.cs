using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections;
using System.Text.Json;


namespace InfoCenter.DataProvider.Tests
{
    public static class BaseTestData
    {
        public static IEnumerable QueryTestParams
        {
            get
            {
                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query1\\query.icx",
                    QueryName = "Query1",
                    TargetFolder = "/Personaldaten",
                    QueryMaxWaitTime = 30,
                    RemoveQueryAfterTest = true,
                    QueryParamValues = new() {
                        { 1, "3910" },
                        { 2, "20250101" },
                        { 3, "0" }
                    }
                });
            }
        }

        /// <summary>
        /// Test parameters for query6 — a slow-running query used to verify concurrent execution
        /// state transitions (ICW-296 / ICS-277). The query must take long enough in the EXECUTING
        /// phase for the 200 ms delta poll to observe the WAITING → EXECUTING transition.
        /// Adjust QueryParamValues to match the actual query6 parameter IDs and values.
        /// </summary>
        public static IEnumerable Query6TestParams
        {
            get
            {
                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query6\\query.icx",
                    QueryName = "Query6",
                    TargetFolder = "/Personaldaten",
                    QueryMaxWaitTime = 120,
                    RemoveQueryAfterTest = true,
                    QueryParamValues = new() {
                        { 1, "3910" },
                        { 2, "20250101" },
                        { 3, "0" }
                    }
                });
            }
        }
    }


    [TestFixture]
    public class BaseTests
    {
        private ICSTestEnvironment _env;
        private QueryTestParameters? _testParameters;
        private QueryDTO? _queryDTO;

        private ILogger<BaseTests> _logger;

        private static readonly string TEST_USER = "USER1";
        private static readonly string TEST_PWD = "USER1";
        private static readonly string TEST_TENANT = "3910";

        [SetUp]
        public async Task Setup()
        {
            _env = await ICSTestEnvironment.CreateEnvAsync(
                workDirectory: Environment.GetEnvironmentVariable("NUNIT_WORK_DIRECTORY"),
                restServiceUrl: Environment.GetEnvironmentVariable("SERVICE_URL"),
                schemaFolderPath: Environment.GetEnvironmentVariable("JSON_SCHEMA_PATH"),
                yamlMailSchemaPath: Environment.GetEnvironmentVariable("YAML_MAIL_SCHEMA_PATH"),
                mailTemplatePath: Environment.GetEnvironmentVariable("MAIL_TEMPLATE_PATH"),
                dataContainerSchemaPath: Environment.GetEnvironmentVariable("DATA_CONTAINER_SCHEMA_PATH"),
                maxQueryExecTimeSec: Environment.GetEnvironmentVariable("MAX_QUERY_EXEC_TIME_SEC"),
                logFileName: "InfoCenter.DataProvider.Tests.BaseTests.log",
                pollFrequencyDefault: Environment.GetEnvironmentVariable("POLL_FREQUENCY_DEFAULT"),
                pollFrequencyHigh: Environment.GetEnvironmentVariable("POLL_FREQUENCY_HIGH"));
            _logger = _env._serviceProvider.GetRequiredService<ILogger<BaseTests>>();
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"SETUP: {testName}");
            await CleanupExecutionsTestData();
            await CleanupStaticTestData();
        }

        private async Task CleanupTest()
        {
            //delete query
            if (_testParameters != null && _testParameters.RemoveQueryAfterTest && _queryDTO != null)
            {
                int queryId = _queryDTO.Id;
                var delResult = await _env.DataProvider.RemoveQueryAsync(_env.SessionContext, _queryDTO.Id);
                Assert.That(delResult?.Success, Is.True, delResult?.ErrorDetails?.ErrorMessage ??
                    $"RemoveQueryAsync failed for query id {queryId}");
                _testParameters = null;
                _queryDTO = null;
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
                        .Where(e => e.Name.StartsWith("Query1") || e.Name.StartsWith("Query6"))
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
                        .Where(e => e.Name.StartsWith("Query1") || e.Name.StartsWith("Query6"))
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

        /// <summary>
        /// Clean up any existing test queries and results from previous test runs
        /// </summary>
        private async Task CleanupStaticTestData()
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
                        .Where(q => q.Name.StartsWith("testlookup"))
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


        private async Task ExecuteQuery(QueryTestParameters queryTestParams)
        {
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            var queryExecRes = await _env.ExecuteQueryAsync(_queryDTO, queryParameters);
            Assert.That(queryExecRes?.Success, Is.True,
                queryExecRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {queryExecRes.Data.State} for execId {queryExecRes.Data.Id}");

            // Try to load the result metadata for the query result
            var resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, queryExecRes.Data.ResultID, NavigationType.Result);
            Assert.That(resultMetaData?.Success, Is.True,
                queryExecRes.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata");
            Assert.IsNotNull(resultMetaData.Data);

            var resultDto = resultMetaData?.Data as ResultDTO;
            Assert.NotNull(resultDto, resultMetaData?.ErrorDetails?.ErrorMessage ?? "Failed to get ResultDTO");
            Assert.Greater(resultDto.QueryId, 0, resultMetaData?.ErrorDetails?.ErrorMessage ?? "QueryId must be greater than 0");
            Assert.Greater(resultDto.QueryExecId, 0, resultMetaData?.ErrorDetails?.ErrorMessage ?? "QueryExecId must be greater than 0");

        }


        [TearDown]
        public async Task TearDown()
        {
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"TEARDOWN: {testName}");
            await CleanupTest();
            await _env.DisposeAsync();
        }


        [Test]
        public async Task LoginLogoutSession()
        {
            Assert.IsNotNull(_env.DataProvider);
            var loginResult = await _env.DataProvider.GetSession(TEST_USER, TEST_PWD, TEST_TENANT, new List<LevelScope> { LevelScope.USER, LevelScope.TENANT, LevelScope.INSTANCE });
            Assert.That(loginResult.Success, loginResult.ErrorDetails?.ErrorMessage);

            // CHANGED: Create SessionContext for logout
            var sessionContext = new SessionContextDTO
            {
                SessionToken = loginResult.Data.SessionToken,
                UserId = loginResult.Data.UserId,
                LevelScopes = loginResult.Data.LevelScopes
            };

            Assert.IsTrue(!string.IsNullOrEmpty(sessionContext.SessionToken), $"LoginLogoutSession(): Login of user {TEST_USER} failed.");

            // CHANGED: Use SessionContext instead of session token
            var logoutResult = await _env.DataProvider.LogoutAsync(sessionContext);
            Assert.That(logoutResult.Success, logoutResult.ErrorDetails?.ErrorMessage);
            Assert.That(logoutResult.Data.LoggedOut, $"LoginLogoutSession(): Logout of user {TEST_USER} failed.");

            // CHANGED: Use SessionContext for post-logout call
            var callResAfterLogout = await _env.DataProvider.GetNavigationMenu(sessionContext);
            Assert.That(!callResAfterLogout.Success,
                $"GetNavigationMenu() succeeded, but must fail because session of user {TEST_USER} has been logged out.");
        }

        [Test]
        public async Task GetNavigationMenuItems()
        {
            Assert.IsNotNull(_env.DataProvider);
            var navMenu = await _env.DataProvider.GetNavigationMenu(_env.SessionContext);
            Assert.IsTrue(navMenu.Success, navMenu.ErrorDetails != null ?
                navMenu.ErrorDetails.ErrorMessage : "");
            Assert.IsNotEmpty(navMenu.Data);

            Dictionary<Tuple<int, NavigationType>, NavigationTreeItemDTO> menuItems
                = new Dictionary<Tuple<int, NavigationType>, NavigationTreeItemDTO>();
            foreach (var menuItem in navMenu.Data)
            {
                Assert.IsNotNull(menuItem);
                menuItems.Add(Tuple.Create(menuItem.Id, menuItem.NavigationType), menuItem);
            }

            const int MAX_ITEMS = 1; //To reduce processing to only one item per type
            int cntResultsLoaded = 0;
            int cntQueriesLoaded = 0;
            foreach (var item in menuItems)
            {
                Assert.IsNotNull(item);
                int itemId = item.Key.Item1;
                var itemNavType = item.Key.Item2;
                if (itemNavType != NavigationType.Folder)
                {
                    var itemDetailsRes = await _env.DataProvider.GetNavigationMenuItem(
                            _env.SessionContext, id: itemId, idNavigationType: itemNavType, requestedNavigationType: itemNavType);

                    Warn.If(!itemDetailsRes.Success,
                        itemDetailsRes.ErrorDetails != null ? itemDetailsRes.ErrorDetails.ErrorMessage : "");
                    if (itemDetailsRes.Success)
                    {
                        NavigationMenuItemDTO itemDetails = itemDetailsRes.Data;
                        Assert.IsNotEmpty(itemDetails.Name);

                        //Expects query, result set or execution
                        Assert.Contains(itemDetails.NavigationType, new List<NavigationType>
                                { NavigationType.Query, NavigationType.Result, NavigationType.QueryExecution },
                                $"Unexpected type: {itemDetails.NavigationType}");
                        if (itemDetails.NavigationType == NavigationType.Query)
                        {
                            var queryDetails = itemDetails as QueryDTO;
                            foreach (var param in queryDetails.Parameters)
                            {
                                Assert.IsNotEmpty(param.Name);
                                Assert.IsNotNull(param.Datatype);
                            }
                            cntQueriesLoaded++;
                        }
                        else if (itemDetails.NavigationType == NavigationType.Result)
                        {
                            var resultDetails = itemDetails as ResultDTO;
                            if (resultDetails.QueryId.HasValue)
                                Assert.Greater(resultDetails.QueryId, 0);
                            if (resultDetails.QueryExecId.HasValue)
                                Assert.Greater(resultDetails.QueryExecId, 0);
                            cntResultsLoaded++;
                        }
                    }
                }
                if (cntQueriesLoaded >= MAX_ITEMS && cntResultsLoaded >= MAX_ITEMS) // to reduce unit test time, load limited count of items
                    break;
            }
        }

        [Test]
        public async Task GetNavigationMenuItemsFiltered()
        {
            //Read recursively queries + result types, not filtered
            Assert.IsNotNull(_env.DataProvider);
            var itemsAll = await _env.DataProvider.GetNavigationMenuItems(_env.SessionContext,
                new List<NavigationType> { NavigationType.Query, NavigationType.Folder }, true, false);
            Assert.IsTrue(itemsAll.Success, itemsAll.ErrorDetails != null ?
                itemsAll.ErrorDetails.ErrorMessage : "Read all items not filtered failed.");
            Assert.IsNotEmpty(itemsAll.Data);

            //Read queries recursively, not filtered
            var itemsQueries = await _env.DataProvider.GetNavigationMenuItems(_env.SessionContext,
                new List<NavigationType> { NavigationType.Query }, true, false);
            Assert.IsTrue(itemsQueries.Success, itemsQueries.ErrorDetails != null ?
                itemsQueries.ErrorDetails.ErrorMessage : "Read all queries not filtered failed.");
            Assert.IsNotEmpty(itemsQueries.Data);

            //Read result sets recursively, not filtered
            var itemsFolders = await _env.DataProvider.GetNavigationMenuItems(_env.SessionContext,
                new List<NavigationType> { NavigationType.Folder }, true, false);
            Assert.IsTrue(itemsFolders.Success, itemsFolders.ErrorDetails != null ?
                itemsFolders.ErrorDetails.ErrorMessage : "Read all result sets not filtered failed.");
            Assert.IsNotEmpty(itemsFolders.Data);

            //Sum of filtered reading of queries + results must be same as count of objects retrieved without filter
            int sumQueriesAndResults = itemsQueries.Data.Count() + itemsFolders.Data.Count();
            Assert.That(sumQueriesAndResults == itemsAll.Data.Count(),
                $"Sum of queries and results is {sumQueriesAndResults} but expected to be {itemsAll.Data.Count()}");
        }

        [Test]
        public async Task GetNavigationMenuItemsAsync()
        {
            Assert.IsNotNull(_env.DataProvider);
            int taskCnt = 5;

            List<Task<Response<IEnumerable<NavigationTreeItemDTO>>>> tasks = new List<Task<Response<IEnumerable<NavigationTreeItemDTO>>>>();// { task1, task2, task3, task4 };
            for (int i = 0; i < taskCnt; i++)
            {
                tasks.Add(_env.DataProvider.GetNavigationMenu(_env.SessionContext));
            }
            var resultAll = await Task.WhenAll(tasks);
            //Response<IEnumerable<NavigationTreeItemDTO>>? previous = null;
            int index = 1;
            foreach (var task in tasks)
            {
                index++;
                Assert.IsTrue(task.Result.Success, task.Result.ErrorDetails != null ?
                    task.Result.ErrorDetails.ErrorMessage : $"Task {index} failed.");
            }
        }


        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.QueryTestParams))]
        public async Task ExecuteQueryByGetItems(QueryTestParameters queryTestParams)
        {
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            //Initial list of dynamic items
            Response<IEnumerable<NavigationTreeItemDTO>>? navItemsRes =
                await _env.DataProvider.GetNavigationMenuDynamicItems(_env.SessionContext);
            Assert.That(navItemsRes?.Success, Is.True,
                navItemsRes.ErrorDetails?.ErrorMessage ?? "Failed loading initial list of dynamic data");

            //Start asynchronous query execution
            var startedQueryExecStateRes = await _env.DataProvider.ExecuteQuery(_env.SessionContext,
                _queryDTO.Id, queryParameters, null, false);

            Assert.IsTrue(startedQueryExecStateRes.Success, startedQueryExecStateRes.ErrorDetails?.ErrorMessage
                ?? "Query execution failed");
            Assert.IsNotNull(startedQueryExecStateRes.Data);
            var queryStartStateExec = startedQueryExecStateRes.Data as QueryExecutionDTO;
            Assert.IsNotNull(queryStartStateExec);
            QueryStateType? curState = queryStartStateExec.State;
            Response<ResultDTO>? resultMetaData = null;

            //Subscribe to query state updates. This callback code will be executed when dynamic data changed since last request to load dynamic data by one of those methods:
            // - GetNavigationMenuDynamicItems()
            // - GetNavigationMenuDynamicChanges()
            // - GetNavigationMenuItems() with parameter loadDynamic==true
            NavigationTreeItemDTO? navItemUpdatedDto = null;
            _env.DynChangeNotifier.Subscribe(_env.SessionContext.SessionToken, async (SessionContext, newLastChange, changes) =>
            {
                //Check in the changes if the execution started above is now finished
                if (changes != null)
                {
                    //Check if started execution is among updated executions?
                    navItemUpdatedDto = changes.FirstOrDefault(
                        changesData => (changesData.Id == queryStartStateExec.Id));
                    if (navItemUpdatedDto != null)
                    {
                        curState = navItemUpdatedDto.ExecState;
                    }
                    else
                    {
                        //curState = QueryStateType.FAILED; // It is not an error. We simply received list of changes of other executions which might have been started
                        string receivedChangesJson = JsonSerializer.Serialize(changes);
                        _logger.LogWarning("Received list of dynamic changes, but not for the expected execId: {execId}. Received changes: {Json}",
                            queryStartStateExec.Id, receivedChangesJson);
                    }
                }
                else
                {
                    curState = QueryStateType.FAILED;
                    _logger.LogError("Received notification of dynamic changes, but list of changes is empty!");
                }
            });

            //This loop demonstrates the waiting by client until the query execution will be finished.
            DateTime waitStartTime = DateTime.UtcNow;
            while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
            {
                TimeSpan elapsed = DateTime.UtcNow - waitStartTime;
                if (elapsed.TotalSeconds > _env.MaxQueryExecTimeSec)
                {
                    _env.DynChangeNotifier.Unsubscribe(_env.SessionContext.SessionToken);
                    Assert.Fail($"Query execution timeout: Waited {_env.MaxQueryExecTimeSec} seconds for execution {queryStartStateExec.Id} to complete. " +
                        $"Current state: {curState}. This may indicate server issues or notification problems.");
                }
                await Task.Delay(500);
            }
            //Execution finished -> unsubscribe
            _env.DynChangeNotifier.Unsubscribe(_env.SessionContext.SessionToken);
            Assert.That(curState == QueryStateType.FINISHED, Is.True, $"Query execution failed with state {curState}");

            //Get result directly by execId, without loading query execution before
            resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, navItemUpdatedDto.Id, NavigationType.QueryExecution);

            // Try to load the result metadata for the query result
            Assert.That(resultMetaData?.Success, Is.True,
            resultMetaData?.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata");
            Assert.IsNotNull(resultMetaData.Data);

            var resultDto = resultMetaData?.Data as ResultDTO;
            Assert.NotNull(resultDto, resultMetaData?.ErrorDetails?.ErrorMessage ?? "Failed to get ResultDTO");
            Assert.Greater(resultDto.QueryId, 0, resultMetaData?.ErrorDetails?.ErrorMessage ?? "QueryId must be greater than 0");
            Assert.Greater(resultDto.QueryExecId, 0, resultMetaData?.ErrorDetails?.ErrorMessage ?? "QueryExecId must be greater than 0");

        }
        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.QueryTestParams))]
        public async Task GetResult_AfterExecutionDeleted_ShouldReturnError(QueryTestParameters queryTestParams)
        {
            // Arrange - Execute query and get result
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            var queryExecStateRes = await _env.ExecuteQueryAsync(_queryDTO, queryParameters, mailNotify: false, waitExecutionFinish: true);

            Assert.That(queryExecStateRes?.Success, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {queryExecStateRes.Data.State} for execId {queryExecStateRes.Data.Id}");

            int resultId = queryExecStateRes.Data.ResultID;
            int execId = queryExecStateRes.Data.Id;

            // Verify result can be loaded before deletion
            var resultMetaDataBeforeDelete = await _env.DataProvider.GetResult(_env.SessionContext, resultId, NavigationType.Result);
            Assert.That(resultMetaDataBeforeDelete?.Success, Is.True,
                resultMetaDataBeforeDelete.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata before deletion");
            Assert.IsNotNull(resultMetaDataBeforeDelete.Data);

            // Act - Delete the execution (which should also delete the result per ICS-244)
            var deleteResult = await _env.DataProvider.RemoveExecutionAsync(_env.SessionContext, execId, RemoveType.Delete);
            Assert.That(deleteResult.Success, Is.True, deleteResult.ErrorDetails?.ErrorMessage ?? $"Failed to delete execution {execId}");

            // Assert - Try to get the deleted result, should return error
            var resultMetaDataAfterDelete = await _env.DataProvider.GetResult(_env.SessionContext, resultId, NavigationType.Result);
            Assert.That(resultMetaDataAfterDelete?.Success, Is.False,
                "GetResult should return error when result is deleted");
            Assert.That(resultMetaDataAfterDelete?.ErrorDetails, Is.Not.Null,
                "ErrorDetails should be present when result is not found");
            Assert.That(resultMetaDataAfterDelete?.Data, Is.Null,
                "Data should be null when result is deleted");

            // Verify error message indicates result not found
            Assert.That(resultMetaDataAfterDelete?.ErrorDetails?.ErrorMessage, Is.Not.Null.And.Not.Empty,
                "Error message should indicate result not found or deleted");
        }

        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.QueryTestParams))]
        public async Task ExecuteQueriesCheckStates(QueryTestParameters queryTestParams)
        {
            DateTime testStartTime = DateTime.UtcNow;
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            /////// Execute same query 3 times and check their result after they are all completed ///////

            HashSet<int> startedExecutions = new();
            HashSet<int> finishedExecutions = new();

            for (int i = 0; i <= 3; i++) //Start 3 executions of the query
            {
                var queryExecStateRes = await _env.DataProvider.ExecuteQuery(_env.SessionContext, _queryDTO.Id,
                    queryParameters, null, false, resultNameMatch: $"{_queryDTO.Name}({i + 1})");

                Assert.IsTrue(queryExecStateRes.Success, queryExecStateRes.ErrorDetails?.ErrorMessage ?? "Query execution failed");
                Assert.IsNotNull(queryExecStateRes.Data);
                Assert.IsTrue(queryExecStateRes.Success);
                var queryStateExec = queryExecStateRes.Data as QueryExecutionDTO;
                //QueryStateType execStateType = queryStateExec.State;

                startedExecutions.Add(queryStateExec.Id);
                //QueryStateType finalState = QueryStateType.NOT_INITIALIZED;

                Response<QueryExecutionDTO>? queryExecFinishedRes = null;
                //Subscribe to completion of query execution. This callback code will be executed when Query execution finishes.
                _env.QueryExecStateNotifier.Subscribe(queryStateExec.Id, async (execId, newState) =>
                {
                    try
                    {
                        if (newState == QueryStateType.FINISHED || newState == QueryStateType.FAILED)
                            finishedExecutions.Add(execId); // Condition to break the waiting loop: when all started executions are finished

                    }
                    catch (Exception ex)
                    {
                        Assert.Fail(ex.Message);
                    }
                    //queryExecFinishedRes to be used to load the Result grid by GetNavigationMenuItem()
                });
            }

            //This loop demonstrates the waiting by client until the query execution will be finished.
            DateTime waitStartTime = DateTime.UtcNow;
            while (finishedExecutions.Count < startedExecutions.Count)
            {
                TimeSpan elapsed = DateTime.UtcNow - waitStartTime;
                if (elapsed.TotalSeconds > _env.MaxQueryExecTimeSec)
                {
                    Assert.Fail($"Query execution timeout: Waited {_env.MaxQueryExecTimeSec} seconds for {startedExecutions.Count} executions to complete. " +
                        $"Only {finishedExecutions.Count} finished. Started execution IDs: [{string.Join(", ", startedExecutions)}]. " +
                        $"Finished execution IDs: [{string.Join(", ", finishedExecutions)}]. This may indicate server issues or notification problems.");
                }
                await Task.Delay(500);
            }

            //Get all query execution state at once.
            var queryExecutions = await _env.DataProvider.GetExecutionsAsync(_env.SessionContext, stateFilter: null, createdAfter: testStartTime);
            if (queryExecutions != null)
            {
                Assert.IsTrue(queryExecutions.Success, queryExecutions.ErrorDetails?.ErrorMessage ?? "GetExecutionsAsync() failed");
                foreach (var queryExecution in queryExecutions.Data)
                {
                    //Check results of query executions which has been started in this test only
                    if (startedExecutions.Contains(queryExecution.Id))
                    {
                        Assert.That(queryExecution.State == QueryStateType.FINISHED, Is.True,
                            $"Query execution failed, message={queryExecution.ErrMsg}, nr={queryExecution.ErrNr}");

                        // Try to load the result metadata for the query result
                        var resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, queryExecution.ResultID,
                                NavigationType.Result);
                        Assert.IsNotNull(resultMetaData.Data);
                        Assert.That(resultMetaData?.Data is ResultDTO, Is.True,
                            resultMetaData?.ErrorDetails?.ErrorMessage ?? $"Failed to get ResultDTO with id {queryExecution.ResultID}");
                    }
                }
            }
        }


        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.QueryTestParams))]
        public async Task ExecuteQueryCheckFilteredStates(QueryTestParameters queryTestParams)
        {
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            DateTime executionSubmitTime = DateTime.UtcNow;
            await Task.Delay(1500); //Wait 1s to ensure the filtered requested for query execution find the execution newer than executionSubmitTime 

            var queryExecStateRes = await _env.DataProvider.ExecuteQuery(_env.SessionContext, _queryDTO.Id, queryParameters, null, false);

            Assert.IsTrue(queryExecStateRes.Success, queryExecStateRes.ErrorDetails?.ErrorMessage ?? "Query execution failed");
            Assert.IsNotNull(queryExecStateRes.Data);
            var queryStateExec = queryExecStateRes.Data as QueryExecutionDTO;
            QueryStateType execStateType = queryStateExec.State;

            QueryStateType curState = QueryStateType.NOT_INITIALIZED;

            Response<QueryExecutionDTO>? execution = null;

            //Subscribe to update of query execution state. This callback code will be executed when Query execution state changes.
            //Currently we are interested in the event of query finished/failed state.
            //But in the case of integration into UI also query state updates can be relevant to update the UI state
            _env.QueryExecStateNotifier.Subscribe(queryStateExec.Id, async (execId, newState) =>
            {
                if (newState == QueryStateType.FINISHED || newState == QueryStateType.FAILED)
                {
                    curState = newState;
                    execution = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, queryStateExec.Id);
                }

                //execution can be used to load the Result grid by GetNavigationMenuItem()
            });

            //First filtered request should return the query in not finished state
            var filteredStates = await _env.DataProvider.GetExecutionsAsync(_env.SessionContext, new List<QueryStateType>
                    { QueryStateType.WAITING, QueryStateType.EXECUTING},
                executionSubmitTime);
            Assert.IsTrue(filteredStates.Success, filteredStates.ErrorDetails?.ErrorMessage ?? "Query execution states check failed");
            Assert.IsNotNull(filteredStates.Data);
            var foundExecs = filteredStates.Data.Select(x => x.Id).ToHashSet();
            Assert.IsTrue(foundExecs.Contains(queryStateExec.Id),
                $"Not found the expected query execution by id {queryStateExec.Id}");

            //This loop demonstrates the waiting by client until the query execution will be finished.
            DateTime waitStartTime = DateTime.UtcNow;
            while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
            {
                TimeSpan elapsed = DateTime.UtcNow - waitStartTime;
                if (elapsed.TotalSeconds > _env.MaxQueryExecTimeSec)
                {
                    Assert.Fail($"Query execution timeout: Waited {_env.MaxQueryExecTimeSec} seconds for execution {queryStateExec.Id} to complete. " +
                        $"Current state: {curState}. This may indicate server issues or notification problems.");
                }
                await Task.Delay(1000);
            }

            Assert.That(execution?.Success, Is.True,
                execution?.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {curState} for execId {queryStateExec.Id}");

            // Try to load the result metadata for the query result
            var resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, execution.Data.ResultID,
                NavigationType.Result);
            Assert.That(resultMetaData?.Success, Is.True,
                execution.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata");
            Assert.IsNotNull(resultMetaData.Data);
            Assert.That(resultMetaData?.Data is ResultDTO, Is.True,
                resultMetaData?.ErrorDetails?.ErrorMessage ?? "Failed to get ResultDTO");

        }

        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.QueryTestParams))]
        public async Task ExecuteQueryTest(QueryTestParameters queryTestParams)
        {
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            var queryExecStateRes = await _env.ExecuteQueryAsync(_queryDTO, queryParameters, mailNotify: false, waitExecutionFinish: true);

            Assert.That(queryExecStateRes?.Success, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {queryExecStateRes.Data.State} for execId {queryExecStateRes.Data.Id}");

            // Try to load the result metadata for the query result
            var resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, queryExecStateRes.Data.ResultID, NavigationType.Result);
            Assert.That(resultMetaData?.Success, Is.True,
                resultMetaData.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata");
            Assert.IsNotNull(resultMetaData.Data);

            var resultDto = resultMetaData?.Data as ResultDTO;
            Assert.NotNull(resultDto, resultMetaData?.ErrorDetails?.ErrorMessage ?? "Failed to get ResultDTO");
            Assert.Greater(resultDto.QueryId, 0, resultMetaData?.ErrorDetails?.ErrorMessage ?? "QueryId must be greater than 0");
            Assert.Greater(resultDto.QueryExecId, 0, resultMetaData?.ErrorDetails?.ErrorMessage ?? "QueryExecId must be greater than 0");

        }

        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.QueryTestParams))]
        public async Task SetExecutionAttributes(QueryTestParameters queryTestParams)
        {
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            var queryExecStateRes = await _env.ExecuteQueryAsync(_queryDTO, queryParameters, mailNotify: false, waitExecutionFinish: true);

            Assert.That(queryExecStateRes?.Success, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {queryExecStateRes.Data.State} for execId {queryExecStateRes.Data.Id}");

            //Set attributes of the execution

            Dictionary<ExecAttType, string> execAttrs = new()
            {
                {  ExecAttType.IsFavourite,  "1" }
            };

            try
            {
                await _env.DataProvider.SetExecAttributesAsync(_env.SessionContext, queryExecStateRes.Data.Id, execAttrs);
            }
            catch (Exception ex)
            {
                Assert.Fail($"Unexpected error on set execution parameters: {ex.Message}");
            }

            // Try to load the result metadata for the query result
            var execWithAttrs = await _env.DataProvider.GetExecutionAsync(_env.SessionContext,
                queryExecStateRes.Data.Id);
            Assert.That(execWithAttrs?.Success, Is.True,
                execWithAttrs.ErrorDetails?.ErrorMessage ?? "Failed to get execution with saved attributes");
            Assert.IsNotNull(execWithAttrs.Data.Attributes);
            Assert.That(execWithAttrs?.Data.Attributes?.ContainsKey(ExecAttType.IsFavourite), Is.True,
                "Execution does not contain the expected FAV flag");
            Assert.That(execWithAttrs?.Data.Attributes?.ContainsKey(ExecAttType.IsFavourite), Is.True,
                "Execution does not contain the expected OPENED flag");

            // Remove the attributes again
            try
            {
                await _env.DataProvider.SetExecAttributesAsync(_env.SessionContext, queryExecStateRes.Data.Id, attributes: null);
            }
            catch (Exception ex)
            {
                Assert.Fail($"Unexpected error on set execution parameters: {ex.Message}");
            }
            var execWithoutAttrs = await _env.DataProvider.GetExecutionAsync(_env.SessionContext,
                queryExecStateRes.Data.Id);
            Assert.That(execWithoutAttrs?.Success, Is.True,
                execWithoutAttrs.ErrorDetails?.ErrorMessage ?? "Failed to get execution after removing attributes");
            Assert.That(execWithoutAttrs.Data.Attributes == null, Is.True,
                $"Execution expected to have no attributes");
        }

        /// <summary>
        /// ICW-296 / ICS-277 — Verifies that concurrent query executions expose the correct
        /// intermediate states via the get-items delta poll mechanism.
        ///
        /// Scenario:
        ///   Two executions of query6 are submitted back-to-back without waiting.
        ///   ICS can only run one execution at a time, so exec2 must wait in the WAITING queue
        ///   while exec1 is being processed.
        ///
        /// Assertions:
        ///   1. exec1 must be observed in EXECUTING state via the dynamic-change delta poll
        ///      (proves ICS-277 backend fix is active — get-items with changeAfterDatetime now
        ///      returns EXECUTING items, not only FINISHED).
        ///   2. By the time exec1 is first seen as EXECUTING, exec2 must have been explicitly
        ///      returned by at least one get-items delta with state WAITING.
        ///      NOTE: exec2 need not appear in the SAME delta as exec1's EXECUTING transition —
        ///      delta semantics only return items that CHANGED since the last poll, so exec2
        ///      may have appeared as WAITING in an earlier delta and then been absent (unchanged).
        ///      What matters is that exec2 was returned at some point, not silently omitted.
        ///      If exec2 was NEVER returned by any delta poll, ICS-277 is not fully fixed.
        ///   3. Both executions must complete with state FINISHED.
        ///
        /// Note: query6 must be a slow-running query so the EXECUTING phase lasts longer than
        /// the 200 ms high-frequency poll interval, giving the test a reliable observation window.
        /// </summary>
        [Test, TestCaseSource(typeof(BaseTestData), nameof(BaseTestData.Query6TestParams))]
        public async Task ExecuteQueryByGetItems_ConcurrentExecutions_WaitingAndExecutingStates(
            QueryTestParameters queryTestParams)
        {
            _testParameters = queryTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (queryTestParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = queryTestParams.QueryParamValues[param.Id];
            }

            // Register the session for dynamic change tracking.
            // This call sets LastDynamicChangeTime, which is the changeAfterDatetime baseline
            // for all subsequent delta polls. It must happen BEFORE executions are submitted.
            var initialDynItems = await _env.DataProvider.GetNavigationMenuDynamicItems(_env.SessionContext);
            Assert.That(initialDynItems?.Success, Is.True,
                initialDynItems?.ErrorDetails?.ErrorMessage ?? "Failed to load initial dynamic items");

            // --- State tracking (written from background notifier callback, read from wait loop) ---
            // lastKnownStates is populated ONLY when get-items actually returns an item.
            // A missing key means ICS never delivered that execution in any delta — that itself
            // is an ICS-277 failure, not a safe "assume WAITING" fallback.
            var lastKnownStates = new ConcurrentDictionary<int, QueryStateType?>();
            QueryStateType? exec2StateWhenExec1BecameExecuting = null;
            bool exec2StateWhenExec1BecameExecutingCaptured = false;
            bool exec1EverSeenExecuting = false;
            bool exec1Finished = false;
            bool exec2Finished = false;
            int exec1Id = 0;
            int exec2Id = 0;

            // Subscribe BEFORE starting executions so no delta is missed between submission
            // and subscription. The callback skips processing until both IDs are known.
            _env.DynChangeNotifier.Subscribe(_env.SessionContext.SessionToken,
                async (_, _, changes) =>
                {
                    if (changes == null || exec1Id == 0 || exec2Id == 0)
                        return;

                    // Update last known state for each execution — ONLY when get-items returns it.
                    // Do not default missing entries; absence means ICS did not return the item.
                    foreach (var change in changes.Where(c => c.Id == exec1Id || c.Id == exec2Id))
                        lastKnownStates[change.Id] = change.ExecState;

                    // ICS-277 core check: the first time exec1 appears as EXECUTING in a delta,
                    // record exec2's last known state from any previous or current delta.
                    //
                    // Correct ICS-277 behaviour:
                    //   exec2 appears as WAITING in an earlier or same delta → lastKnownStates
                    //   has WAITING for exec2 → captured state = WAITING → assertion passes.
                    //
                    // Remaining ICS-277 bug (feature-ICS-277 build):
                    //   exec2 is NEVER returned by any delta, not even as WAITING → lastKnownStates
                    //   has NO entry for exec2 → captured state = null → assertion fails.
                    if (!exec1EverSeenExecuting &&
                        changes.Any(c => c.Id == exec1Id && c.ExecState == QueryStateType.EXECUTING))
                    {
                        exec1EverSeenExecuting = true;
                        exec2StateWhenExec1BecameExecutingCaptured = true;
                        exec2StateWhenExec1BecameExecuting = lastKnownStates.TryGetValue(exec2Id, out var s2)
                            ? s2
                            : null; // null = exec2 was never returned by any delta → ICS-277 bug
                    }

                    if (lastKnownStates.TryGetValue(exec1Id, out var s1) && s1 == QueryStateType.FINISHED)
                        exec1Finished = true;
                    if (lastKnownStates.TryGetValue(exec2Id, out var s2f) && s2f == QueryStateType.FINISHED)
                        exec2Finished = true;
                });

            // --- Start both executions immediately, without waiting for completion ---
            var exec1Res = await _env.DataProvider.ExecuteQuery(
                _env.SessionContext, _queryDTO.Id, queryParameters,
                sortColumnsAscending: null, notifyWhenFinished: false,
                resultNameMatch: $"{_queryDTO.Name}(1)");
            Assert.That(exec1Res?.Success, Is.True,
                exec1Res?.ErrorDetails?.ErrorMessage ?? "Failed to start execution 1");
            exec1Id = exec1Res.Data.Id;

            var exec2Res = await _env.DataProvider.ExecuteQuery(
                _env.SessionContext, _queryDTO.Id, queryParameters,
                sortColumnsAscending: null, notifyWhenFinished: false,
                resultNameMatch: $"{_queryDTO.Name}(2)");
            Assert.That(exec2Res?.Success, Is.True,
                exec2Res?.ErrorDetails?.ErrorMessage ?? "Failed to start execution 2");
            exec2Id = exec2Res.Data.Id;

            _logger.LogInformation(
                "Started exec1 ID={Exec1Id}, exec2 ID={Exec2Id}. Waiting for both to finish ...",
                exec1Id, exec2Id);

            // --- Wait until both executions reach FINISHED ---
            DateTime waitStart = DateTime.UtcNow;
            while (!exec1Finished || !exec2Finished)
            {
                if ((DateTime.UtcNow - waitStart).TotalSeconds > _env.MaxQueryExecTimeSec)
                {
                    _env.DynChangeNotifier.Unsubscribe(_env.SessionContext.SessionToken);
                    Assert.Fail(
                        $"Timeout after {_env.MaxQueryExecTimeSec}s waiting for executions to complete. " +
                        $"exec1 (ID={exec1Id}) finished={exec1Finished}, " +
                        $"exec2 (ID={exec2Id}) finished={exec2Finished}. " +
                        $"exec1 ever seen EXECUTING={exec1EverSeenExecuting}.");
                }
                await Task.Delay(500);
            }

            _env.DynChangeNotifier.Unsubscribe(_env.SessionContext.SessionToken);

            // --- Assertions ---

            // 1. exec1 must have been seen as EXECUTING via the delta poll (ICS-277 verification).
            //    If this fails, either ICS-277 is not deployed on the connected backend or
            //    query6 executes faster than the 200 ms high-frequency poll interval.
            Assert.That(exec1EverSeenExecuting, Is.True,
                $"ICS-277: exec1 (ID={exec1Id}) was never observed in EXECUTING state via " +
                $"get-items delta poll. Either ICS-277 is not yet deployed or query6 " +
                $"completes too fast to be caught at the current poll interval.");

            // 2. By the time exec1 was first EXECUTING, exec2 must have been explicitly returned
            //    by at least one get-items delta with state WAITING.
            //    null = exec2 was never returned by any delta at all → ICS-277 remaining bug:
            //    WAITING items are silently omitted from get-items delta responses.
            Assert.That(exec2StateWhenExec1BecameExecutingCaptured, Is.True,
                "Internal: exec1 was seen EXECUTING but the capture flag was not set.");
            Assert.That(exec2StateWhenExec1BecameExecuting, Is.Not.Null,
                $"ICS-277 (remaining bug): By the time exec1 (ID={exec1Id}) entered EXECUTING state, " +
                $"exec2 (ID={exec2Id}) had never been returned by any get-items delta poll. " +
                $"get-items with changeAfterDatetime must return WAITING items, not only EXECUTING/FINISHED ones.");
            Assert.That(exec2StateWhenExec1BecameExecuting, Is.EqualTo(QueryStateType.WAITING),
                $"ICS-277: exec2 (ID={exec2Id}) was returned by a delta poll but with unexpected " +
                $"state {exec2StateWhenExec1BecameExecuting} (expected WAITING).");

            // 3. Both executions must complete successfully.
            Assert.That(lastKnownStates[exec1Id], Is.EqualTo(QueryStateType.FINISHED),
                $"exec1 (ID={exec1Id}) must complete with FINISHED.");
            Assert.That(lastKnownStates[exec2Id], Is.EqualTo(QueryStateType.FINISHED),
                $"exec2 (ID={exec2Id}) must complete with FINISHED.");
        }

        [Test]
        public async Task ExecuteQueryWithExistingResultName_ShouldFail()
        {
            // Use first test parameters to create one execution
            var testParams = BaseTestData.QueryTestParams.Cast<TestCaseData>().First().Arguments[0] as QueryTestParameters;
            _testParameters = testParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            Assert.NotNull(_queryDTO);

            //Pairs: key = parameter id, value = parameter value
            Dictionary<int, string> queryParameters = new();
            foreach (var param in _queryDTO.Parameters)
            {
                if (testParams.QueryParamValues.ContainsKey(param.Id))
                    queryParameters[param.Id] = testParams.QueryParamValues[param.Id];
            }

            var queryExecRes = await _env.ExecuteQueryAsync(_queryDTO, queryParameters);
            Assert.That(queryExecRes?.Success, Is.True,
                queryExecRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {queryExecRes.Data.State} for execId {queryExecRes.Data.Id}");

            //Second execution with same parameter (same result name) should fail
            var queryExecRes2 = await _env.ExecuteQueryAsync(_queryDTO, queryParameters);
            Assert.That(queryExecRes2?.Success, Is.False,
                queryExecRes2.ErrorDetails?.ErrorMessage ?? $"Execution should fail, but succeeded for execId {queryExecRes2.Data.Id}");

            //Start with same name should fail with errorcode 1107
            Assert.That(queryExecRes2?.ErrorDetails?.ErrorCode, Is.EqualTo(1107),
                queryExecRes2.ErrorDetails?.ErrorMessage ?? $"Received unexpected error code for execId {queryExecRes2.Data.Id}");

        }
    }
}
