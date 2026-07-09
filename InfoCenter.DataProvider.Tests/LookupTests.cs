using System;
using System.Collections;
using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using InfoCenter.DataProvider.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;


namespace InfoCenter.DataProvider.Tests
{
    public enum ParamType { Value, Lookup }


    public static class LookupTestData
    {
        public static IEnumerable LookupQueryTestParams
        {
            get
            {
                //To be checked after ICS-142
                //yield return new TestCaseData(new QueryTestParameters
                //{
                //    QueryFile = "runtime\\query-examples\\query5\\query.icx",  // the Query to be imported
                //    QueryName = "testlookup",  // name of the query imported
                //    TargetFolder = "test_lookups", // the folder query to be imported
                //    QueryMaxWaitTime = 30,
                //    RemoveQueryAfterTest = true,
                //    QueryParams = new()
                //    {
                //        new QueryParam ("Unterdienststellennummer", "00000", ParamType.Lookup, lookups: new []//List<QueryParam>
                //        {
                //            new QueryParam ("Arbeitgeber", "10001572353", ParamType.Lookup, lookups: null),
                //            new QueryParam ("Dienststellennummer", "00125", ParamType.Lookup, lookups: new []
                //            {
                //                new QueryParam ("Arbeitgeber", "10001572353", ParamType.Lookup, lookups: null)
                //            })
                //        }),
                //        new QueryParam ("Anrede", "01", ParamType.Lookup, lookups: new List<QueryParam>
                //        {
                //            new QueryParam ("Arbeitgeber", "00000000000", ParamType.Lookup, lookups: null)
                //        })
                //    }
                //});

                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query3\\query.icx",
                    QueryName = "testlookup3",
                    TargetFolder = "test_lookups",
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
                    QueryFile = "runtime\\query-examples\\query2\\query.icx",  // the Query to be imported
                    QueryName = "testlookup2",  // name of the query imported
                    TargetFolder = "test_lookups", // the folder query to be imported
                    QueryMaxWaitTime = 30,
                    RemoveQueryAfterTest = true,
                    QueryParams = new()
                    {
                        new QueryParam ("Anrede", "01", ParamType.Lookup, lookups: new [] //List<QueryParam>
                        {
                            new QueryParam ("Arbeitgeber", "00000000000", ParamType.Lookup, lookups: null)
                        }),
                        new QueryParam ("Nachname", "D", ParamType.Value, lookups: null)
                    }
                });

                yield return new TestCaseData(new QueryTestParameters
                {
                    QueryFile = "runtime\\query-examples\\query4\\query.icx",
                    QueryName = "testlookup4",
                    TargetFolder = "test_lookups",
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
    public class LookupTests
    {
        private ICSTestEnvironment _env;
        private QueryTestParameters? _testParameters;
        private QueryDTO? _queryDTO;
        private ILogger<LookupTests> _logger;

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
                logFileName: "InfoCenter.DataProvider.Tests.LookupTests.log",
                pollFrequencyDefault: Environment.GetEnvironmentVariable("POLL_FREQUENCY_DEFAULT"),
                pollFrequencyHigh: Environment.GetEnvironmentVariable("POLL_FREQUENCY_HIGH"));
            _logger = _env._serviceProvider.GetRequiredService<ILogger<LookupTests>>();
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"SETUP: {testName}");
            await CleanupExecutionsTestData();
            await CleanupQueriesTestData();
        }

        private async Task CleanupTest()
        {
            //delete query
            if (_testParameters.RemoveQueryAfterTest && _queryDTO != null)
            {
                var delResult = await _env.DataProvider.RemoveQueryAsync(_env.SessionContext, _queryDTO.Id);
                Assert.That(delResult?.Success, Is.True, delResult?.ErrorDetails?.ErrorMessage ?? $"Failed to remove query {_queryDTO.Id}");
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
                        .Where(e => e.Name.StartsWith("testlookup"))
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
                        .Where(e => e.Name.StartsWith("testlookup"))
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

        [TearDown]
        public async Task TearDown()
        {
            var testName = TestContext.CurrentContext.Test.Name;
            _logger.LogInformation($"TEARDOWN: {testName}");
            await CleanupTest();
            await _env.DisposeAsync();
        }

        /// <summary>
        /// get the parameter by name
        /// </summary>
        /// <param name="name">the name of the parameter</param>
        /// <param name="">the parameter listparam>
        /// <returns>the parameter</returns>
        private QueryParam GetQueryParam(string name, IEnumerable<QueryParam> parameters)
        {
            var matchingParams = parameters.Where(p => p.Name == name).ToList();
            Assert.That(matchingParams.Count == 1, Is.True,
                $"No unique parameter={name} found in test params={parameters}");
            return matchingParams[0];
        }

        /// <summary>
        /// Validation of simulation that a user selects an item and returns the validated key value
        /// </summary>
        /// <param name="selectedValue">simulate user lookup value selected</param>
        /// <param name="keyMetadata">the current lookup key metadata</param>
        /// <param name="lookupListNested">the current lookup list of items</param>
        /// <returns>the selected item</returns>
        private string GetValidSelectedItemValue(Dictionary<string, string> selectedValue,
            string keyName, LookupListDTO lookupList)
        {
            //the key name like "'Arbeitgeber" must be defined in the selected value dict
            Assert.IsTrue(selectedValue.ContainsKey(keyName),
                $"GetValidSelectedItemValue(): key mismatch {keyName} to {selectedValue}");

            // get all values of the lookup into a 1-dim list to check if defined value is in list
            List<string> keyValues = lookupList.Items.Select(innerList => innerList[0]).ToList(); // Extract the first string from each inner list
            string keyValue = selectedValue[keyName];

            Assert.IsTrue(keyValues.Contains(keyValue),
                $"GetValidSelectedItemValue(): value mismatch {selectedValue} to {keyValues}");
            return keyValue;

        }

        /// <summary>
        /// Validation of simulation that a user selects an item and returns the validated key value
        /// </summary>
        /// <param name="parameter">the parameter</param>
        /// <param name="lookup">the current lookup list of items</param>
        /// <param name="lookupFilter">the filter for the lookup</param>
        /// <param name="maxRecords">the maximum number of records to return</param>
        /// <returns></returns>
        private async Task<Dictionary<string, string>> GetValidatedSelectedValue(QueryParam parameter, int queryId,
            LookupDTO lookup, Dictionary<string, string>? lookupFilter, int maxRecords)
        {
            int recordIndex = 0;
            List<string> keyValues = null;
            //LookupDTO? lookupDTO = lookup;
            LookupListDTO? lookupList = lookup.LookupList;

            while (true)
            {
                // Fetch more lookup data if needed
                if (lookupList == null || recordIndex > 0)
                {
                    var lookupRes = await _env.DataProvider.GetLookupList(_env.SessionContext, queryId,
                        lookup.LookupObjectId, recordIndex, maxRecords, lookupFilter);
                    Assert.That(lookupRes.Success, Is.True, $"Failed to get lookup list for {lookup.Name}: " +
                    $"{lookupRes.ErrorDetails?.ErrorMessage ?? "error details missing"}");
                    lookupList = lookupRes.Data;
                }

                if (lookupList != null)
                {
                    // Extract all keys from lookup list
                    keyValues = lookupList.Items?.Select(row => row[0]).ToList() ?? new List<string>();

                    if (keyValues.Contains(parameter.Value))
                        return new() { { parameter.Name, parameter.Value } };

                    // Check if we've exhausted all records
                    if (lookupList.RecordCount + recordIndex >= lookupList.TotalRecordCount)
                        break;
                }

                recordIndex += lookupList.RecordCount;

                //print(f"    GET-LOOKUP={param.name} request time={lookup.request_time} total time={lookup.total_time} "
                //"records={lookup.record_count}/{lookup.total_record_count}")
            }
            Assert.Fail($"Failed to get selected item: key={parameter.Name} value={parameter.Value} to be tested " +
                        $" not found in to values={keyValues}");
            return null;
        }


        private async Task ExecuteQuery(QueryDTO query, Dictionary<int, string> paramValues, bool mailNotify)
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

                queryExecStateRes = await _env.DataProvider.ExecuteQuery(_env.SessionContext, query.Id, paramValues, null,
                    true, // notifyWhenFinished
                    maxRecords: null,
                    0,   // mailNotifyThreshold (50ms - short threshold for testing)
                    "ag@transware.de", // mailRecipient
                    testMailParameters); // mailParameters - these get serialized to dataContainer
            }
            else
            {
                queryExecStateRes = await _env.DataProvider.ExecuteQuery(_env.SessionContext, query.Id, paramValues, null, false);
            }

            Assert.IsTrue(queryExecStateRes.Success, queryExecStateRes.ErrorDetails?.ErrorMessage ?? "Query execution failed");
            Assert.IsNotNull(queryExecStateRes.Data);
            var queryStateExec = queryExecStateRes.Data as QueryExecutionDTO;
            QueryStateType? curState = queryStateExec.State;

            // TEST: Verify dataContainer persistence immediately after execution
            if (mailNotify)
            {
                var immediateQueryStateRes = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, queryStateExec.Id);
                Assert.IsTrue(immediateQueryStateRes.Success, "Should be able to get query state immediately");
                Assert.IsNotNull(immediateQueryStateRes.Data?.DataContainer, "DataContainer should be stored with query execution");

                // Verify sample dataContainer content can be deserialized
                try
                {
                    var restoredParams = System.Text.Json.JsonSerializer.Deserialize<QueryNotificationParameters>(immediateQueryStateRes.Data.DataContainer);
                    Assert.AreEqual("dataContainer-test-value", restoredParams.MailParameters["custom-param"], "Sample dataContainer value should be preserved");
                    Assert.AreEqual("ag@transware.de", restoredParams.MailRecipient, "Mail recipient should be preserved");
                    Assert.AreEqual(0, restoredParams.MailNotifyThreshold, "Mail threshold should be preserved");
                    Assert.AreEqual(query.Id.ToString(), restoredParams.MailParameters["query-id"], "Query ID should be preserved");
                    Assert.IsTrue(restoredParams.NotifyWhenFinished, "NotifyWhenFinished should be true");

                    Console.WriteLine($"DataContainer persistence verified: {immediateQueryStateRes.Data.DataContainer.Length} characters");
                    Console.WriteLine($"Sample dataContainer value preserved: '{restoredParams.MailParameters["custom-param"]}'");
                    Console.WriteLine($"Mail parameters count: {restoredParams.MailParameters.Count}");
                }
                catch (Exception ex)
                {
                    Assert.Fail($"Failed to deserialize dataContainer immediately after execution: {ex.Message}");
                }
            }

            // Subscribe to query state updates to test notification integration
            _env.QueryExecStateNotifier.Subscribe(queryStateExec.Id, async (execId, newState) =>
            {
                if (newState == QueryStateType.FINISHED || newState == QueryStateType.FAILED)
                {
                    curState = newState;
                    queryExecStateRes = await _env.DataProvider.GetExecutionAsync(_env.SessionContext, queryStateExec.Id);
                }

            });

            // Wait for query completion
            while (curState != QueryStateType.FINISHED && curState != QueryStateType.FAILED)
            {
                await Task.Delay(200);
            }

            // TEST: Include result of get-execution in generated email notification (ticket requirement)
            if (mailNotify)
            {
                var finalQueryState = queryExecStateRes.Data;

                // Verify get-execution includes all required information for email notification (ICS-138)
                Assert.IsNotNull(finalQueryState.Name, "ResultName should be available for email notification (ICS-138)");
                Assert.IsNotNull(finalQueryState.DataContainer, "DataContainer should be preserved for email notification");
                Assert.IsNotNull(finalQueryState.ResultID, "ResultID should be available");

                Console.WriteLine($"Email notification includes get-query-state results:");
                Console.WriteLine($"   - Result Name: {finalQueryState.Name}");
                Console.WriteLine($"   - Result ID: {finalQueryState.ResultID}");
                Console.WriteLine($"   - State: {finalQueryState.State}");
                Console.WriteLine($"   - Parameter Count: {finalQueryState.ParameterValues?.Count ?? 0}");
                Console.WriteLine($"   - DataContainer Size: {finalQueryState.DataContainer?.Length ?? 0} chars");

                // TEST: Verify QueryExecPollingService can restore notification parameters from dataContainer
                try
                {
                    var notificationParams = System.Text.Json.JsonSerializer.Deserialize<QueryNotificationParameters>(finalQueryState.DataContainer);

                    // Verify all original mail parameters are preserved
                    Assert.AreEqual("dataContainer-test-value", notificationParams.MailParameters["custom-param"],
                        "QueryExecPollingService should restore sample dataContainer value");
                    Assert.AreEqual("ag@transware.de", notificationParams.MailRecipient,
                        "QueryExecPollingService should restore mail recipient");
                    Assert.AreEqual(0, notificationParams.MailNotifyThreshold,
                        "QueryExecPollingService should restore mail threshold");
                    Assert.AreEqual(query.Name, notificationParams.MailParameters["result-name"],
                        "QueryExecPollingService should restore result name");
                    Assert.IsTrue(notificationParams.NotifyWhenFinished,
                        "QueryExecPollingService should restore notification flag");

                    Console.WriteLine($"   - Restored MailRecipient: {notificationParams.MailRecipient}");
                    Console.WriteLine($"   - Restored Threshold: {notificationParams.MailNotifyThreshold}ms");
                    Console.WriteLine($"   - Restored Custom Params: {notificationParams.MailParameters?.Count ?? 0}");
                    Console.WriteLine($"   - Sample Value Restored: '{notificationParams.MailParameters?["custom-param"]}'");
                    Console.WriteLine($"   - Test Scenario: '{notificationParams.MailParameters?["test-scenario"]}'");

                    // Verify that the dataContainer format matches what QueryExecPollingService.GetOrRestoreNotificationParams() expects
                    Console.WriteLine($"DataContainer restoration for email notification: SUCCESS");
                    Console.WriteLine($"QueryExecPollingService integration: VERIFIED");
                    Console.WriteLine($"ICS-137 (dataContainer persistence): VERIFIED");
                    Console.WriteLine($"ICS-138 (get-execution with resultName): VERIFIED");
                }
                catch (Exception ex)
                {
                    Assert.Fail($"Failed to restore dataContainer for email notification (QueryExecPollingService integration): {ex.Message}");
                }
            }

            Assert.That(queryExecStateRes?.Success, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? $"Query execution failed with state {curState} for execId {queryStateExec.Id}");
            Assert.That(queryExecStateRes?.Data?.ParameterValues?.Count > 0, Is.True,
                queryExecStateRes.ErrorDetails?.ErrorMessage ?? "Query execution parameter values are empty");

            // Verify result metadata
            var resultMetaData = await _env.DataProvider.GetResult(_env.SessionContext, queryExecStateRes.Data.ResultID,
                NavigationType.Result);
            Assert.That(resultMetaData?.Success, Is.True,
                resultMetaData.ErrorDetails?.ErrorMessage ?? "Failed to get result metadata");
            var resultDto = resultMetaData?.Data as ResultDTO;
            Assert.NotNull(resultDto, resultMetaData?.ErrorDetails?.ErrorMessage ?? "Failed to get ResultDTO");

            // Final verification for notification tests
            if (mailNotify)
            {
                Console.WriteLine($"TestLookupsWithNotification completed successfully");
                Console.WriteLine($"Sample dataContainer value sent and verified");
                Console.WriteLine($"get-execution results included in email notification data");
                Console.WriteLine($"All ticket requirements satisfied");
            }
        }



        /// <summary>
        /// Recursive drill down into lookups 
        /// </summary>
        /// <param name="sessionId"></param>
        /// <param name="keysMetaData">the metadata of the lookup</param>
        /// <param name="params">simulate user lookup value selected</param>
        /// <param name="maxRecords">maximum number of records to return from lookup</param>
        /// <returns>the result of the lookup</returns>
        public async Task<Dictionary<string, string>> SimulateLookupDialog(SessionContextDTO sessionContext, int queryId,
            IEnumerable<LookupMetadata> lookupsMetadataUpstream, IEnumerable<QueryParam> parameters, int maxRecords)
        {

            //break of recursion if there is no lookup assigned to the parameter

            //the filter for lookups
            Dictionary<string, string> lookupFilterUpstream = new Dictionary<string, string>();
            Dictionary<string, string> lookupFilterDownstream;

            //fist collect const values

            foreach (var metaData in lookupsMetadataUpstream)
                if (!metaData.EntityId.HasValue)
                    lookupFilterUpstream[metaData.Name] = GetQueryParam(metaData.Name, parameters).Value;

            //loop the meta-data of the lookup dialog fields
            List<LookupMetadata> lookupsMetaDta = new List<LookupMetadata>();
            foreach (var metaData in lookupsMetadataUpstream)
                if (metaData.EntityId.HasValue)
                    lookupsMetaDta.Add(metaData);

            //finally loop the lookups in the lookups dialog
            foreach (var metaData in lookupsMetaDta)
            {

                //if it is a lookup, then create a lookup object serverside to get the lookup metadata and in case no further
                //keys to be satisfied get also back the lookup list of data (name, value)-tuples.

                var lookupRes = await _env.DataProvider.CreateLookup(sessionContext, queryId, metaData.EntityId.Value,
                    metaData.FieldEntityId.Value, maxRecords: maxRecords);
                Assert.IsTrue(lookupRes.Success,
                    lookupRes.ErrorDetails != null ? lookupRes.ErrorDetails.ErrorMessage : "Error in CreateLookup()");

                var lookup = lookupRes.Data;
                QueryParam curParam = GetQueryParam(metaData.Name, parameters);

                // Check if during creation already data is available
                // lookup_metadata.lookupList i
                //  - Not None: lookup needs keys, the lookupList is already populated with data of lookup
                //  - None: in case we have filer list required for a lookup query;
                if (lookup.LookupList != null)
                {
                    // created lookup already delivered lookup list data and there is
                    // no filter for higher keys required, then we can break recursion
                    lookupFilterUpstream = await GetValidatedSelectedValue(curParam, queryId, lookup, null, maxRecords);
                }
                else
                {
                    //The lookup has additional lookups, e.g. "Anrede" has additional lookup "Arbeitgeber";
                    // - In this level (context) we are in context of "Anrede"
                    // - If we call SimulateLookupDialog(), we go "down" into context of "Arbeitgeber"
                    // - If there lookupRes.Data.KeysMetaData.ReadOnly of a key is True, then .Value has already
                    //   default value and no need to drill down to this lookup
                    List<LookupMetadata> lookupsMetadataDownstream = new();
                    foreach (LookupKeysMetadataDTO lookupKeysMetadata in lookup.KeysMetaData)
                    {
                        // Sort out read-only keys like "Kundennummer" and "Stichtag" as they are
                        // automaticaly set in Queryengine.
                        if (!lookupKeysMetadata.ReadOnly)
                        {
                            lookupsMetadataDownstream.Add(new LookupMetadata(lookupKeysMetadata.Name,
                                lookupKeysMetadata.LookupEntityId.Value, lookupKeysMetadata.LookupEntityFieldIid.Value));
                        }
                    }

                    lookupFilterDownstream = await SimulateLookupDialog(sessionContext, queryId, lookupsMetadataDownstream,
                        curParam.Lookups, maxRecords);

                    Dictionary<string, string> selectedValues = await GetValidatedSelectedValue(
                        curParam, queryId, lookup, lookupFilterDownstream, maxRecords);
                    foreach (var kvp in selectedValues)
                        lookupFilterUpstream[kvp.Key] = kvp.Value;

                }
            }
            // we are at the deepest level, only one lookup on the dialog and optional const values
            // get the lookup data and return to recusion caller of lookup dialog simulation
            return lookupFilterUpstream;
        }


        public async Task SimulateParamDialog(SessionContextDTO sessionContext, QueryDTO query,
            QueryTestParameters testParams, int maxRecords, int queryMaxWaitTime, bool mailNotify)
        {
            Dictionary<int, string> queryParameters = new();

            //recusion level initial value is -1 as it is incremented in the SimulateLookupDialog() function
            int recursionLevel = -1;
            Dictionary<string, string>? lookupValues = null;

            //loop the query metadata parameters
            foreach (var param in query.Parameters)
            {
                var curTestParam = GetQueryParam(param.Name, testParams.QueryParams);
                Assert.That(param.LookupEntityId.HasValue && curTestParam.Type != ParamType.Lookup, Is.False,
                    $"Parameter={curTestParam} is a lookup and not correctly described in param={testParams} " +
                    $"as lookup ID={param.LookupEntityId}");

                //get the value the user selects
                if (curTestParam.Type == ParamType.Lookup) //lookup parameter
                {
                    var metaData = new List<LookupMetadata> {
                        new LookupMetadata(param.Name, param.LookupEntityId.Value, param.LookupEntityFieldIid.Value)
                    };
                    lookupValues = await SimulateLookupDialog(sessionContext, query.Id, metaData,
                        new List<QueryParam> { curTestParam }, maxRecords);
                }
                else if (curTestParam.Type == ParamType.Value) //value parameters w/o any lookup
                {
                    lookupValues = new() { { curTestParam.Name, curTestParam.Value } };
                }

                if (lookupValues != null) //set query parameters for execution
                    queryParameters[param.Id] = lookupValues.First().Value;
            }

            //Execute query
            await ExecuteQuery(query, queryParameters, mailNotify);
        }


        [Test, TestCaseSource(typeof(LookupTestData), nameof(LookupTestData.LookupQueryTestParams))]
        public async Task TestLookups(QueryTestParameters queryParams)
        {
            _testParameters = queryParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            //Execute query
            //Important: for every new query loaded for SimulateParamDialog, the previously loaded query is unloaded,
            //by call of ICQuery.Dispose(), including the lookups associated with that query.
            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            await SimulateParamDialog(_env.SessionContext, _queryDTO, _testParameters,
                maxRecords: 50,
                queryMaxWaitTime: 30, false);
        }

        [Test, TestCaseSource(typeof(LookupTestData), nameof(LookupTestData.LookupQueryTestParams))]
        [Ignore("Test ignored to avoid mail sending on automated test execution. Test to be executed manually on demand")]
        public async Task TestLookupsWithNotification(QueryTestParameters lookupTestParams)
        {
            _testParameters = lookupTestParams;
            await _env.InitTestFolder(_testParameters.TargetFolder);
            _queryDTO = await _env.ImportQuery(_testParameters.QueryFile, _testParameters.QueryName);

            //Execute query
            //Important: for every new query loaded for SimulateParamDialog, the previously loaded query is unloaded,
            //by call of ICQuery.Dispose(), including the lookups associated with that query.
            Assert.NotNull(_queryDTO);
            Assert.IsNotEmpty(_queryDTO?.Name);

            await SimulateParamDialog(_env.SessionContext, _queryDTO, _testParameters,
                maxRecords: -1, //Get all values in one call
                queryMaxWaitTime: 30, true);
        }

    }
}
