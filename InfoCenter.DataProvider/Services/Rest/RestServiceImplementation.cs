using InfoCenter.Common.Enums;
using InfoCenter.Common.Helpers;
using InfoCenter.Common.ICSObjects;
using InfoCenter.Common.Models;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Models.Constant;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Utilities;
using InfoCenter.Http.Configuration;
using InfoCenter.Http.Retry;
using InfoCenter.Http.Services;
using InfoCenter.Http.Validation;
using Microsoft.Extensions.Logging;
using System.Text;
using System.Text.Json.Nodes;


namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary> 
    /// Provides REST-based communication with the InfoCenter backend APIs. 
    /// Implements various operations such as login, object retrieval, query execution, and result fetching. 
    /// </summary> 
    public class RestServiceImplementation : BaseHttpService, IRestServiceImplementation
    {
        private readonly ISchemaValidator _schemaValidator;

        /// <summary> 
        /// Initializes a new instance of the <see cref="RestServiceImplementation"/> class. 
        /// </summary> 
        /// <param name="client">The HTTP client for making requests.</param> 
        /// <param name="config">The HTTP client configuration.</param> 
        /// <param name="retryPolicy">The retry policy provider.</param> 
        /// <param name="schemaValidator">The service used to validate JSON payloads against schemas.</param> 
        /// <param name="logger">The logger instance.</param> 
        public RestServiceImplementation(
            HttpClient client,
            IHttpClientConfig config,
            IHttpRetryPolicyProvider retryPolicy,
            ISchemaValidator schemaValidator,
            ILogger<RestServiceImplementation> logger)
            : base(client, config, retryPolicy, logger)
        {
            _schemaValidator = schemaValidator;
        }

        /// <summary> 
        /// Logs into the InfoCenter service using the provided credentials. 
        /// </summary> 
        /// <param name="login">The user login name.</param> 
        /// <param name="pwd">The user password.</param> 
        /// <param name="tenant">The tenant code.</param> 
        /// <returns>A session token as a string if login succeeds.</returns> 
        public async Task<string> LoginAsync(string login, string pwd, string tenant)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/service/login-payload-schema.json",
                    ["version"] = 1
                },
                ["tenantCode"] = tenant,
                ["login"] = login,
                ["password"] = pwd
            };

            string credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{login}:{pwd}"));
            SetAuthentication("Basic", credentials);

            return await SendRequest(ApiEndPoints.Login, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Performs delegated login to the InfoCenter service using surrogate credentials and external authentication claims. 
        /// </summary> 
        /// <param name="surrogateUserName">Surrogate username for ICS authentication</param> 
        /// <param name="surrogateUserPwd">Surrogate password for ICS authentication</param> 
        /// <param name="tenantCode">Tenant code</param> 
        /// <param name="aciService">ACI service identifier</param> 
        /// <param name="authProviderServiceUrl">URL of the authentication provider service</param> 
        /// <param name="authProviderServiceUser">Username for authentication provider service</param> 
        /// <param name="authProviderServicePwd">Password for authentication provider service</param> 
        /// <param name="claims">Dictionary of claims from OIDC Provider</param> 
        /// <returns>A session token as a string if login succeeds</returns> 
        public async Task<string> LoginDelegateAsync(
            string surrogateUserName,
            string surrogateUserPwd,
            string tenantCode,
            string aciService,
            string authProviderServiceUrl,
            string authProviderServiceUser,
            string authProviderServicePwd,
            Dictionary<string, string> claims)
        {
            // Convert claims dictionary to JSON array format expected by ICS 
            JsonArray claimsArray = new JsonArray();
            foreach (var claim in claims)
            {
                claimsArray.Add(new JsonObject
                {
                    ["name"] = claim.Key,
                    ["value"] = claim.Value
                });
            }

            // Prepare the JSON payload according to login-delegate schema 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/service/login-delegate-payload-schema.json",
                    ["version"] = 1
                },
                ["surrogateUserName"] = surrogateUserName,
                ["surrogateUserPwd"] = surrogateUserPwd,
                ["tenantCode"] = tenantCode,
                ["aciService"] = aciService,
                ["authProviderServiceUrl"] = authProviderServiceUrl,
                ["authProviderServiceUser"] = authProviderServiceUser,
                ["authProviderServicePwd"] = authProviderServicePwd,
                ["claims"] = claimsArray
            };

            return await SendRequest(ApiEndPoints.LoginDelegate, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Logs out of the InfoCenter service using the provided session token. 
        /// </summary> 
        /// <param name="sessionToken">The session token of the logged-in user.</param> 
        public async Task LogoutAsync(string sessionToken)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/service/logout-payload-schema.json",
                    ["version"] = 1
                }
            };
            SetAuthentication("Session", sessionToken);
            await SendRequest(ApiEndPoints.Logout, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Validates a session token by calling the set-instance-settings API. 
        /// This method replaces session caching by validating the token with ICS on each call. 
        /// </summary> 
        /// <param name="sessionToken">The session token to validate.</param> 
        /// <returns>A task representing the asynchronous validation operation. Returns instance settings response with extensions and validation status.</returns> 
        public async Task<ICInstanceSettings> ValidateSessionAsync(string sessionToken)
        {
            try
            {
                JsonObject jsonPayload = new JsonObject
                {
                    ["schema"] = new JsonObject
                    {
                        ["id"] = "http://infocenter.transware.de/ics-webservice/service/instance-settings-payload-schema.json",
                        ["version"] = 1
                    },
                    ["apiValidation"] = "api-validation"
                };

                SetAuthentication("Session", sessionToken);
                string responseJson = await SendRequest(ApiEndPoints.InstanceSettings, jsonPayload.ToJsonString());

                // Parse the response JSON into our response model 
                // Use DtoJsonSerializer for consistency with Common package serialization 
                var response = DtoJsonSerializer.Deserialize<ICInstanceSettings>(responseJson) ?? new ICInstanceSettings();
                response.IsValid = true;

                return response;
            }
            catch (Exception)
            {
                // If any exception occurs during validation, the session is considered invalid 
                return new ICInstanceSettings { IsValid = false };
            }
        }

        /// <summary> 
        /// Retrieves an object by its path in the InfoStore. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="path">The object path.</param> 
        /// <param name="isPathBaseUser">Whether the path is user-based.</param> 
        /// <param name="isPathRelative">Whether the path is relative.</param> 
        /// <returns>The serialized object as a JSON string.</returns> 
        public async Task<string> GetObjectByPath(string sessionToken, string path,
            bool isPathBaseUser, bool isPathRelative)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infostore/get-object-by-path-payload-schema.json",
                    ["version"] = 1
                },
                ["path"] = path,
                ["pathRelation"] = isPathRelative ? "relative" : "absolute",
                ["pathBase"] = isPathBaseUser ? "user" : "tenant",
                ["options"] = null
            };
            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.GetObjectByPath, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Retrieves an object by its unique ID. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="id">The object ID.</param> 
        /// <returns>The serialized object as a JSON string.</returns> 
        public async Task<string> GetObjectById(string sessionToken, int id)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infostore/get-object-payload-schema.json",
                    ["version"] = 1
                },
                ["id"] = id
            };
            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.GetObjectById, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Creates a folder using the provided session token and folder parameters. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="parentFolderId">The ID of the parent folder.</param> 
        /// <param name="pathRelative">The relative path for the new folder.</param> 
        /// <returns>The ID of the created folder.</returns> 
        public async Task<int> CreateFolderAsync(string sessionToken, int parentFolderId, string pathRelative)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infostore/create-folder-payload-schema.json",
                    ["version"] = 1
                },
                ["parentFolderId"] = parentFolderId,
                ["pathRelative"] = pathRelative
            };
            SetAuthentication("Session", sessionToken);
            var createFolderRes = await SendRequest(ApiEndPoints.CreateFolder, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(createFolderRes);
            var folderId = jsonRes["folderId"].GetValue<int>();
            return folderId;
        }

        /// <summary> 
        /// Retrieves the children of a folder object by its ID. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="folderId">The folder ID.</param> 
        /// <returns>The serialized children as a JSON string.</returns> 
        public async Task<string> GetChildrenAsync(string sessionToken, int folderId)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infostore/get-children-payload-schema.json",
                    ["version"] = 1
                },
                ["id"] = folderId
            };

            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.GetChildren, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Retrieves navigation tree items based on specified criteria and modification time threshold. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="scopes">List of scopes to be retrieved.</param> 
        /// <param name="staticData">Flag to retrieve static data.</param> 
        /// <param name="dynamicData">Flag to retrieve dynamic data.</param> 
        /// <param name="loadWorkSet">Flag to retrieve work set items.</param> 
        /// <param name="loadArchiveSet">Flag to retrieve archived items.</param> 
        /// <param name="modifiedAfter">Optional threshold value for dynamic items.</param> 
        /// <returns>The serialized tree items as a JSON string.</returns> 
        public async Task<string> GetItemsAsync(string sessionToken, IEnumerable<LevelScope> scopes,
            bool staticData, bool dynamicData, bool loadWorkSet, bool loadArchiveSet, DateTime? modifiedAfter)
        {
            var levelScopesList = scopes?.ToList() ?? new List<LevelScope>();
            if (levelScopesList.Count == 0)
            {
                levelScopesList = new List<LevelScope> { LevelScope.USER };
            }

            JsonArray jsonLevelScopes = new JsonArray(levelScopesList.Select(scope => JsonValue.Create(scope.ToString())).ToArray());

            JsonArray itemBehavior = new JsonArray();
            if (staticData)
                itemBehavior.Add("STATIC");
            if (dynamicData)
                itemBehavior.Add("DYNAMIC");

            JsonArray itemSource = new JsonArray();
            if (loadWorkSet)
                itemSource.Add("WORKSET");
            if (loadArchiveSet)
                itemSource.Add("ARCHIVESET");

            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/get-items-payload-schema.json",
                    ["version"] = 1
                },
                ["changeAfterDatetime"] = modifiedAfter?.ToString("yyyy-MM-ddTHH:mm:ss.fffffff"),
                ["levelScopes"] = jsonLevelScopes,
                ["itemBehavior"] = itemBehavior,
                ["source"] = itemSource,
                ["emptyFolders"] = true
            };

            SetAuthentication("Session", sessionToken);
            return await SendRequest("/api/infocenter/v1/get-items", jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Retrieves a query definition by its ID. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="queryId">The query ID.</param> 
        /// <returns>The query definition as a JSON string.</returns> 
        public async Task<string> GetQueryAsync(string sessionToken, int queryId)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/get-query-payload-schema.json",
                    ["version"] = 1
                },
                ["queryId"] = queryId
            };

            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.GetQuery, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Imports a query with the specified parameters. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="targetFolderId">The target folder ID for the query.</param> 
        /// <param name="queryName">The name of the query.</param> 
        /// <param name="queryContent">The Base64-encoded query content.</param> 
        /// <returns>The ID of the imported query.</returns> 
        public async Task<int> ImportQueryAsync(string sessionToken, int targetFolderId,
            string queryName, string queryContent)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/import-query-payload-schema.json",
                    ["version"] = 1
                },
                ["targetFolderId"] = targetFolderId,
                ["queryName"] = queryName,
                ["queryContent"] = queryContent
            };
            SetAuthentication("Session", sessionToken);
            string importRes = await SendRequest(ApiEndPoints.ImportQuery, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(importRes);
            var queryId = jsonRes["queryId"].GetValue<int>();
            return queryId;
        }

        /// <summary> 
        /// Removes a query by its ID. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="queryId">The ID of the query to remove.</param> 
        public async Task RemoveQueryAsync(string sessionToken, int queryId)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/remove-query-payload-schema.json",
                    ["version"] = 1
                },
                ["queryId"] = queryId
            };
            SetAuthentication("Session", sessionToken);
            string importRes = await SendRequest(ApiEndPoints.RemoveQuery, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(importRes);
        }

        /// <summary> 
        /// Removes a result object  
        /// </summary> 
        /// <param name="sessionToken">The session token</param> 
        /// <param name="resultId">The ID of the result to remove</param> 
        /// <returns>Empty response indicating success</returns> 
        public async Task RemoveResultAsync(string sessionToken, int resultId)
        {
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/remove-result-payload-schema.json",
                    ["version"] = 1
                },
                ["resultId"] = resultId
            };

            SetAuthentication("Session", sessionToken);
            await SendRequest(ApiEndPoints.RemoveExecution, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Removes a query execution using the specified removal mode. 
        /// </summary> 
        /// <param name="sessionToken">The session token</param> 
        /// <param name="execId">The ID of the query execution to remove</param> 
        /// <param name="removeMode">Remove mode (Archive or Delete)</param> 
        /// <returns>Empty response indicating success</returns> 
        public async Task RemoveExecutionAsync(string sessionToken, int execId, RemoveType removeMode)
        {
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/remove-execution-payload-schema.json",
                    ["version"] = 1
                },
                ["execId"] = execId,
                ["removeMode"] = removeMode == RemoveType.Delete ? "DELETE" : "ARCHIVE"
            };

            SetAuthentication("Session", sessionToken);
            await SendRequest(ApiEndPoints.RemoveExecution, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Restores an archived execution. 
        /// </summary> 
        /// <param name="sessionToken">The session token</param> 
        /// <param name="execId">The ID of the execution to restore</param> 
        public async Task RestoreExecutionAsync(string sessionToken, int execId, string? restoreName = null)
        {
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/restore-execution-payload-schema.json",
                    ["version"] = 1
                },
                ["execId"] = execId,
                ["restoreName"] = restoreName
            };

            SetAuthentication("Session", sessionToken);
            await SendRequest(ApiEndPoints.RestoreExecution, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Renames a query execution. 
        /// </summary> 
        /// <param name="sessionToken">The session token</param> 
        /// <param name="execId">The ID of the query execution to rename</param> 
        /// <param name="newName">The new name for the execution</param> 
        /// <returns>Response with old and new names</returns> 
        public async Task<string> RenameExecutionAsync(string sessionToken, int execId, string newName)
        {
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/rename-execution-payload-schema.json",
                    ["version"] = 1
                },
                ["execId"] = execId,
                ["newName"] = newName
            };

            SetAuthentication("Session", sessionToken);
            var jsonResStr = await SendRequest(ApiEndPoints.RenameExecution, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(jsonResStr);
            string actualName = jsonRes["actualName"].ToString();

            return actualName;
        }


        public async Task SetExecAttributesAsync(string sessionToken, int execId, int userId,
            Dictionary<ExecAttType, string>? attributes)
        {
            JsonArray jsonAttrs = new JsonArray();
            if (attributes != null)
            {
                foreach (var attr in attributes)
                    jsonAttrs.Add(new JsonObject { ["name"] = attr.Key.ToStringValue(), ["value"] = attr.Value });
            }
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/set-execution-attrs-payload-schema.json",
                    ["version"] = 1
                },
                ["execId"] = execId,
                ["userId"] = userId,
                ["attributes"] = jsonAttrs.Count > 0 ? jsonAttrs : null
            };
            SetAuthentication("Session", sessionToken);
            await SendRequest(ApiEndPoints.SetExecutionAttributes, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Gets the execution state of a query by its execution ID. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="execId">The execution ID of the query.</param> 
        /// <returns>An <see cref="ICQueryExecution"/> instance representing the execution state.</returns> 
        public async Task<ICQueryExecution> GetExecutionAsync(string sessionToken, int execId)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/get-execution-payload-schema.json",
                    ["version"] = 1
                },
                ["execId"] = execId
            };

            SetAuthentication("Session", sessionToken);
            string jsonResStr = await SendRequest(ApiEndPoints.GetExecution, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(jsonResStr);
            var queryExecStateObj = jsonRes["execution"]?.AsObject();
            return ICQueryExecution.CreateInstance(queryExecStateObj);
        }

        /// <summary> 
        /// Gets all query execution states for specified user filtering criteria. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="userId">The user ID.</param> 
        /// <param name="tenantCode">The tenant code.</param> 
        /// <param name="login">The login of the user.</param> 
        /// <param name="execStatesFilter">Filter of execution states. null = no filter</param> 
        /// <param name="createdAfter">Filter by creation time in UTC time. null = no filter</param> 
        /// <param name="changedAfter">Filter by change time in UTC time. null = no filter</param> 
        /// <returns>A collection of <see cref="ICQueryExecution"/> instances.</returns> 
        public async Task<IEnumerable<ICQueryExecution>> GetExecutionsAsync(string sessionToken, int userId, string tenantCode, string login,
            IEnumerable<QueryStateType>? execStatesFilter, DateTime? createdAfter, DateTime? changedAfter)
        {
            JsonArray? stateFilter = execStatesFilter == null ? null :
                new JsonArray(execStatesFilter.Select(s => JsonValue.Create(s.ToString())).ToArray());

            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/get-executions-payload-schema.json",
                    ["version"] = 1
                },
                ["userId"] = userId,
                ["tenantCode"] = tenantCode,
                ["login"] = login,
                ["execState"] = stateFilter,
                ["createdAfter"] = createdAfter?.ToString("yyyy-MM-ddTHH:mm:ss.fffffff"),
                ["changedAfter"] = changedAfter?.ToString("yyyy-MM-ddTHH:mm:ss.fffffff"),
            };

            SetAuthentication("Session", sessionToken);
            string jsonResStr = await SendRequest(ApiEndPoints.GetExecutions, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(jsonResStr);
            List<ICQueryExecution> executions = new();
            if (jsonRes != null && jsonRes.ContainsKey("executions") && jsonRes["executions"] is JsonArray execArray)
            {
                foreach (var execItem in execArray)
                {
                    var execItemObj = execItem.AsObject();
                    executions.Add(ICQueryExecution.CreateInstance(execItemObj));
                }
            }
            return executions;
        }

        /// <summary> 
        /// Executes a query with the specified parameters. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="queryId">The query ID to execute.</param> 
        /// <param name="isForCount">True to retrieve record count only.</param> 
        /// <param name="queryParams">Query parameters.</param> 
        /// <param name="sortColumnsAscending">Sorting preferences.</param> 
        /// <param name="notificationParams">Email notification parameters.</param> 
        /// <param name="resultNameMatch">Result name pattern.</param> 
        /// <param name="dataContainer">Data container for additional execution context.</param> 
        /// <returns>The execution ID.</returns> 
        public async Task<int> ExecuteQueryAsync(string sessionToken, int queryId, bool isForCount,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending,
            QueryNotificationParameters notificationParams, string? resultNameMatch = null,
            int? maxRecords = null, string? dataContainer = null)
        {
            //Query parameters, key = paramId, value = param string value 
            JsonArray jsonParams = new JsonArray();
            if (queryParams != null)
            {
                foreach (var qp in queryParams)
                {
                    jsonParams.Add(new JsonObject
                    {
                        ["parameterId"] = qp.Key,
                        ["value"] = qp.Value
                    });
                }
            }

            //Query sort order, key = col name, value = "asc" or "desc" 
            JsonArray jsonSortOrder = sortColumnsAscending != null ? new JsonArray { sortColumnsAscending
                .Select(colSort => new JsonObject {
                    ["name"] = colSort.Key, ["order"] = colSort.Value ? "asc" : "desc" })}
            : new JsonArray();

            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/exec-query-payload-schema.json",
                    ["version"] = 1
                },
                ["queryId"] = queryId,
                ["isQueryForCount"] = isForCount,
                ["parameters"] = jsonParams,
                ["sortOrder"] = jsonSortOrder,
                ["maxRecords"] = maxRecords, //ICL-79: Remove limit of 10000 records 
                ["resultNameMatch"] = resultNameMatch,
                ["dataContainer"] = dataContainer
            };

            SetAuthentication("Session", sessionToken);
            string execResJson = await SendRequest(ApiEndPoints.ExecuteQuery, jsonPayload.ToJsonString());
            JsonObject jsonRes = JsonParsingUtility.ParseToJsonObject(execResJson);
            var execId = jsonRes["execId"].GetValue<int>();
            return execId;
        }

        /// <summary> 
        /// Retrieves the result of a previously executed query. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="id">ID of the result or query execution.</param> 
        /// <param name="navigationType">Type of the ID to retrieve the result metadata for.</param> 
        /// <returns>The result metadata as a JSON string.</returns> 
        public async Task<string> GetResultAsync(string sessionToken, int id, NavigationType navigationType)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/get-result-payload-schema.json",
                    ["version"] = 1
                }
            };
            if (navigationType == NavigationType.Result)
                jsonPayload["resultId"] = id;
            else if (navigationType == NavigationType.QueryExecution)
                jsonPayload["execId"] = id;

            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.GetResult, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Creates a lookup object for the specified entity and field. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="lookupEntId">The lookup entity ID.</param> 
        /// <param name="lookupEntFieldId">The lookup entity field ID.</param> 
        /// <param name="maxRecords">Maximum number of records to return.</param> 
        /// <returns>The lookup metadata and initial data as a JSON string.</returns> 
        public async Task<string> CreateLookupAsync(string sessionToken, int lookupEntId, int lookupEntFieldId,
            int maxRecords = 25)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/create-lookup-payload-schema.json",
                    ["version"] = 1
                },
                ["lookupEntityId"] = lookupEntId,
                ["lookupEntityFieldIid"] = lookupEntFieldId,
                ["maxRecords"] = maxRecords
            };

            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.CreateLookup, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Retrieves lookup data for a specified lookup object. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="lookupObjectId">The lookup object ID.</param> 
        /// <param name="recordIndex">The starting record index.</param> 
        /// <param name="maxRecords">Maximum number of records to return.</param> 
        /// <param name="filterList">Optional filter criteria.</param> 
        /// <returns>List data from the lookup object as a JSON string.</returns> 
        public async Task<string> GetLookupAsync(string sessionToken, long lookupObjectId, int recordIndex,
            int maxRecords, IEnumerable<KeyValuePair<string, string>>? filterList)
        {
            JsonArray? filter = filterList == null || !filterList.Any() ? null :
                new JsonArray(filterList.Select(kvp =>
                    new JsonObject { ["name"] = kvp.Key, ["value"] = kvp.Value }).ToArray());

            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/get-lookup-payload-schema.json",
                    ["version"] = 1
                },
                ["lookupObjectId"] = lookupObjectId,
                ["recordIndex"] = recordIndex,
                ["maxRecords"] = maxRecords,
                ["filterList"] = filter != null ? filter : null
            };

            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.GetLookup, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Releases a lookup object and its system resources. 
        /// </summary> 
        /// <param name="sessionToken">The session token.</param> 
        /// <param name="lookupObjectId">The lookup object ID to release.</param> 
        /// <returns>Response indicating the operation result.</returns> 
        public async Task<string> ReleaseLookupAsync(string sessionToken, long lookupObjectId)
        {
            // Prepare the JSON payload as a string 
            JsonObject jsonPayload = new JsonObject
            {
                ["schema"] = new JsonObject
                {
                    ["id"] = "http://infocenter.transware.de/ics-webservice/infocenter/release-lookup-payload-schema.json",
                    ["version"] = 1
                },
                ["lookupObjectId"] = lookupObjectId
            };

            SetAuthentication("Session", sessionToken);
            return await SendRequest(ApiEndPoints.ReleaseLookup, jsonPayload.ToJsonString());
        }

        /// <summary> 
        /// Sends a request to the specified endpoint with the provided payload. 
        /// Validates both request and response against JSON schemas. 
        /// </summary> 
        /// <param name="requestUrl">The request URL endpoint.</param> 
        /// <param name="payload">The JSON payload to send.</param> 
        /// <returns>The response content as a string.</returns> 
        private async Task<string> SendRequest(string requestUrl, string payload)
        {
            string correlationId = Guid.NewGuid().ToString("N").Substring(0, 4);
            string apiName = requestUrl.Split('/').LastOrDefault() ?? "unknown";
            // Log request 
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            Console.WriteLine($"[{timestamp}] [REQ] [{apiName}] [{correlationId}] {payload}");

            StringContent payloadContent = new StringContent(payload, Encoding.UTF8, "application/json");
            _schemaValidator.Validate(payload);
            var response = await PostAsync(requestUrl, payloadContent);

            string result = await response.Content.ReadAsStringAsync();

            // Log response with same correlation ID 
            timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            Console.WriteLine($"[{timestamp}] [RES] [{apiName}] [{correlationId}]{result}");
            //if validation error, write failed response, not return to fail
            try
            {
                _schemaValidator.Validate(result); // Validate response 
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
                Console.WriteLine($"Invalid [REQ] [{apiName}] [{correlationId}] {payload}");
                Console.WriteLine($"Invalid [RES] [{apiName}] [{correlationId}]{result}");
                throw new SchemaValidationException("Invalid JSON format.", ex);
            }

            if (!response.IsSuccessStatusCode)
            {
                // Use DtoJsonSerializer for consistency with Common package serialization 
                ErrorDetails? errDetails = DtoJsonSerializer.Deserialize<ErrorDetails>(result);
                if (errDetails != null)
                    throw new DataProviderException(errDetails);
                else
                    throw new DataProviderException($"Error in the call '{requestUrl}' result: {result}",
                        ErrCodes.ErrorProcessingError, "SendPost");
            }
            return result;
        }
    }
}