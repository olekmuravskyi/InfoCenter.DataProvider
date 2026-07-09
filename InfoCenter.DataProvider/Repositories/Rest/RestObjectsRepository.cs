using InfoCenter.Common.Constants;
using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Helpers;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace InfoCenter.DataProvider.Repositories.Rest
{
    /// <summary>
    /// Repository for managing ICObjects (folders, queries, results) through REST service integration and in-memory caching.
    /// </summary>
    internal sealed class RestObjectsRepository : IICObjectsRepository
    {
        private readonly IMemoryCache _cache;
        private readonly IRestServiceImplementation _restService;
        private readonly ILogger<RestObjectsRepository> _logger;

        private const string ICQueryCacheKeyPrefix = "ICQueries_Cache_";
        //Semaphore to prevent race conditions during build of cache
        private static readonly SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1);

        /// <summary>
        /// Initializes a new instance of the <see cref="RestObjectsRepository"/> class.
        /// </summary>
        /// <param name="metaDataRepo">The metadata repository for retrieving entity information.</param>
        /// <param name="cache">The in-memory cache instance.</param>
        /// <param name="restService">REST service implementation for communicating with backend.</param>
        /// <param name="logger">Logger instance for logging errors and diagnostics.</param>
        public RestObjectsRepository(IMemoryCache cache,
            IRestServiceImplementation restService,
            ILogger<RestObjectsRepository> logger)
        {
            _cache = cache;
            _restService = restService;
            _logger = logger;
        }

        private async Task<T?> GetOrCreateCacheAsync<T>(string key, Func<Task<T?>> factory, TimeSpan expiration)
        {
            if (!_cache.TryGetValue(key, out T cached))
            {
                await _semaphore.WaitAsync();
                try
                {
                    if (!_cache.TryGetValue(key, out cached))
                    {
                        cached = await factory();
                        if (cached != null)
                        {
                            _cache.Set(key, cached, new MemoryCacheEntryOptions
                            {
                                AbsoluteExpirationRelativeToNow = expiration
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to generate cache value for key: {CacheKey}", key);
                }
                finally
                {
                    _semaphore.Release();
                }
            }
            return cached;
        }


        public async Task<GetItemsResult> GetICObjects(string token, IEnumerable<LevelScope> levelScopes,
            bool loadStatic, bool loadDynamic, bool loadWorkSet, bool loadArchiveSet, DateTime? modifiedAfter,
            IEnumerable<NavigationType>? objectTypes, string startsWith = "")
        {
            ObjectsCollection icObjects = new();
            List<ICObject> items = new List<ICObject>();
            List<ICObject> rootItems = new();
            DateTime? maxChangedTime = await LoadItems(token, levelScopes, loadStatic, loadDynamic, loadWorkSet, loadArchiveSet, modifiedAfter, icObjects, rootItems);

            if (icObjects != null)
                items = icObjects.GetObjects(rootItems,
                    objectTypes == null || objectTypes.Contains(NavigationType.Folder),
                    objectTypes == null || objectTypes.Contains(NavigationType.Query),
                    objectTypes == null || objectTypes.Contains(NavigationType.Result),
                    objectTypes == null || objectTypes.Contains(NavigationType.QueryExecution),
                    startsWith);
            return new GetItemsResult { Objects = items, MaxChangeDate = maxChangedTime };
        }

        public async Task<ICFolder?> CreateFolderAsync(string sessionToken, int parentFolderId, string pathRelative)
        {
            var folderId = await _restService.CreateFolderAsync(sessionToken, parentFolderId, pathRelative);
            string folderResponse = await _restService.GetObjectById(sessionToken, folderId);
            JsonObject? folderJsonObject = JsonObject.Parse(folderResponse)?.AsObject();
            if (folderJsonObject != null && folderJsonObject.TryGetPropertyValue("object", out var objNode)
                && objNode != null)
            {
                return await LoadObject(sessionToken, objNode as JsonObject, null, null) as ICFolder;
            }
            return null;
        }

        public async Task<ICFolder?> GetFolderAsync(string sessionToken, string pathRelative)
        {
            var foundObjectRes = await _restService.GetObjectByPath(sessionToken, pathRelative, true, true);
            JsonObject? foundRes = JsonParsingUtility.ParseToJsonObject(foundObjectRes);
            if (foundRes != null && foundRes.TryGetPropertyValue("object", out var foundObject) &&
                foundObject is JsonObject obj &&
                obj.TryGetPropertyValue("objectType", out var objType) &&
                obj.TryGetPropertyValue("id", out var objectId) &&
                objType?.GetValue<string>() == "Folder")
            {
                string objResponse = await _restService.GetObjectById(sessionToken, objectId.GetValue<int>());
                JsonObject? objDetails = JsonObject.Parse(objResponse)?.AsObject();
                if (objDetails != null && objDetails.TryGetPropertyValue("object", out var objDetailsNode)
                    && objDetailsNode != null)
                {
                    return await LoadObject(sessionToken, objDetailsNode as JsonObject, null, null) as ICFolder;
                }
            }
            return null;
        }


        public async Task<ICQuery?> GetQueryDetails(string token, int queryId)
        {
            //Queries are cached for performance reasons, because get-query is time consuming operation            
            string cacheKey = $"{ICQueryCacheKeyPrefix}{queryId}";
            ICQuery? query = await GetOrCreateCacheAsync<ICQuery>(cacheKey, async () =>
            {
                try
                {
                    string jsonResponse = await _restService.GetObjectById(token, queryId);
                    JsonObject? jsonObject = JsonObject.Parse(jsonResponse)?.AsObject();
                    if (jsonObject != null && jsonObject.TryGetPropertyValue("object", out var objNode))
                    {
                        if (objNode != null)
                            return await LoadObject(token, objNode as JsonObject, null, null) as ICQuery;
                    }
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogError(ex, "REST call failed while getting object ID {ObjectId}", queryId);
                    throw;
                }
                catch (JsonException ex)
                {
                    _logger.LogError(ex, "Failed to parse JSON for object ID {ObjectId}", queryId);
                    throw;
                }
                return null;
            }, TimeSpan.FromMinutes(1));

            if (query != null && !query.DetailsLoaded) //Load base information about the object (if it was not a cached)
            {
                string jsonDetailsResponse = await _restService.GetQueryAsync(token, queryId);
                JsonObject? jsonDetails = JsonParsingUtility.ParseToJsonObject(jsonDetailsResponse);

                if (jsonDetails != null)
                {
                    await LoadQueryDetailsAsync(query, jsonDetails);
                    await LoadParamsAsync(query, jsonDetails);
                    await LoadSortOrderAsync(query, jsonDetails);
                    query.DetailsLoaded = true;
                }
            }
            return query;
        }


        public async Task<ICResult?> GetResultDetails(string token, int id, NavigationType navigationType)
        {
            //load result by resultId or execId
            string jsonDetailsResponse = await _restService.GetResultAsync(token, id, navigationType);
            JsonObject? rsJsonDetails = JsonParsingUtility.ParseToJsonObject(jsonDetailsResponse);

            ICResult? res = ICResult.CreateInstance(null, null, rsJsonDetails);
            if (res != null)
            {
                if (rsJsonDetails.TryGetPropertyValue("resultId", out var nodeResultId))
                    res.Id = nodeResultId.GetValue<int>();

                if (rsJsonDetails.TryGetPropertyValue("uniqueColumn", out var nodeUniqueCol))
                    res.UniqueColumnName = nodeUniqueCol.GetValue<string>() ?? string.Empty;

                if (rsJsonDetails.TryGetPropertyValue("tableName", out var nodeTabName))
                    res.Table = nodeTabName?.GetValue<string>();

                if (rsJsonDetails.TryGetPropertyValue("isTempResult", out var nodeIsTempRes))
                    res.IsTemp = nodeIsTempRes?.GetValue<bool>() ?? false;

                if (rsJsonDetails.TryGetPropertyValue("queryId", out var nodeQueryId))
                    res.QueryId = nodeQueryId?.GetValue<int>();

                if (rsJsonDetails.TryGetPropertyValue("execId", out var nodeQueryExecId))
                    res.QueryExecId = nodeQueryExecId?.GetValue<int?>();

                await LoadColumnsAsync(navigationType, res, rsJsonDetails);
                res.DetailsLoaded = true;
            }
            return res;
        }

        public async Task<int> ImportQueryAsync(string sessionToken, int targetFolderId,
            string queryName, string queryContent)
            => await _restService.ImportQueryAsync(sessionToken, targetFolderId, queryName, queryContent);

        public async Task RemoveQueryAsync(string sessionToken, int queryId)
            => await _restService.RemoveQueryAsync(sessionToken, queryId);

        public async Task RestoreExecutionAsync(string sessionToken, int execId, string? restoreName = null)
        {
            try
            {
                await _restService.RestoreExecutionAsync(sessionToken, execId, restoreName);
                _logger.LogInformation("Execution {ExecId} restored from archive", execId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to restore archived execution {ExecId}", execId);
                throw;
            }
        }

        public async Task RemoveExecutionAsync(string sessionToken, int execId, RemoveType removeMode) => await _restService.RemoveExecutionAsync(sessionToken, execId, removeMode);

        public async Task RemoveResultAsync(string sessionToken, int resultId) => await _restService.RemoveResultAsync(sessionToken, resultId);

        public async Task<string> RenameExecutionAsync(string sessionToken, int execId, string newName) => await _restService.RenameExecutionAsync(sessionToken, execId, newName);

        public async Task SetExecAttributesAsync(string sessionToken, int execId, int userId,
            Dictionary<ExecAttType, string>? attributes)
            => await _restService.SetExecAttributesAsync(sessionToken, execId, userId, attributes);

        public async Task<int> ExecuteQueryAsync(string token, int queryId,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending,
            QueryNotificationParameters notificationParams, string? resultNameMatch = null,
            int? maxRecords = null, string? dataContainer = null)
        {
            return await _restService.ExecuteQueryAsync(token, queryId, false, queryParams,
                    sortColumnsAscending, notificationParams, resultNameMatch, maxRecords, dataContainer);
        }


        public async Task<ICQueryExecution> GetExecutionAsync(string token, int execId)
        {
            var queryExec = await _restService.GetExecutionAsync(token, execId);

            if (queryExec != null)
            {
                await InitQueryOfExecution(token, queryExec);
            }
            return queryExec;
        }


        public async Task<IEnumerable<ICQueryExecution>> GetExecutionsAsync(string token, int userId,
            string tenantCode, string login, IEnumerable<QueryStateType>? execStatesFilter,
            DateTime? createdAfter, DateTime? changedAfter)
        {
            var queryExecutions = await _restService.GetExecutionsAsync(token, userId, tenantCode, login,
                execStatesFilter, createdAfter, changedAfter);

            // To be decided: what to do with executions of a Query which has been deleted?
            foreach (var queryExec in queryExecutions)
            {
                await InitQueryOfExecution(token, queryExec);
            }
            return queryExecutions;
        }


        public async Task<ICLookup?> CreateLookup(string token, ICQuery? query, int lookupEntityId,
            int lookupEntityFieldId, int maxRecords)
        {
            var lookupJsonStr = await _restService.CreateLookupAsync(token, lookupEntityId, lookupEntityFieldId, maxRecords);
            JsonObject? lookupJson = JsonParsingUtility.ParseToJsonObject(lookupJsonStr);
            var lookup = ICLookup.CreateInstance(lookupJson, query);
            if (lookup != null)
            {
                lookup.OnLookupDisposed += async lookupObjectId =>
                {
                    await _restService.ReleaseLookupAsync(token, lookupObjectId);
                };
            }
            return lookup;
        }


        public async Task<ICLookup?> GetLookupList(string token, ICQuery? query, long lookupId, int recordIndex,
            int maxRecords, Dictionary<string, string>? filters)
        {
            var lookupJsonStr = await _restService.GetLookupAsync(token, lookupId,
                recordIndex, maxRecords, filters);
            JsonObject? lookupJson = JsonParsingUtility.ParseToJsonObject(lookupJsonStr);

            //TODO Split ICLookup and ICLookupList into separate classes?
            return ICLookup.CreateInstance(lookupJson, query);
        }


        private async Task InitQueryOfExecution(string token, ICQueryExecution queryExec)
        {
            try
            {
                ICObject? icObject = await GetQueryDetails(token, queryExec.QueryID);
                if (icObject is ICQuery icQuery)
                {
                    queryExec.Query = icQuery;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to enrich query execution {QueryId}", queryExec.QueryID);
            }
        }


        private async Task<DateTime?> LoadItems(string sessionToken, IEnumerable<LevelScope> levelScopes, bool loadStatic,
            bool loadDynamic, bool loadWorkset, bool loadArchiveSet, DateTime? modifiedAfter, ObjectsCollection objCollection, List<ICObject> rootObjects)
        {
            DateTime? maxChanged = null;
            try
            {
                string jsonResponse = await _restService.GetItemsAsync(sessionToken, levelScopes,
                    loadStatic, loadDynamic, loadWorkSet: loadWorkset, loadArchiveSet: loadArchiveSet, modifiedAfter);
                JsonObject? jsonRes = JsonParsingUtility.ParseToJsonObject(jsonResponse);

                Dictionary<int, JsonObject> treeObjects = new();
                Dictionary<int, HashSet<int>> childsIndex = new();
                Dictionary<int, int> parents = new();
                HashSet<int> rootItems = new();
                //string datetimeformat = "yyyy-MM-ddTHH:mm:ss.ffffffZ";
                string? maxChangedStr = jsonRes.TryGetPropertyValue("maxChangeDatetime", out var maxChangedNode) ?
                    maxChangedNode?.GetValue<string>() : null;
                if (!string.IsNullOrEmpty(maxChangedStr) && maxChangedStr != "null" &&
                    DateTime.TryParse(maxChangedStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsedDateTime))
                    maxChanged = parsedDateTime;

                if (jsonRes != null && jsonRes.TryGetPropertyValue("itemList", out var itemsNode) &&
                    itemsNode is JsonArray itemsArray)
                {
                    //Build the hierarchical map of raw JsonObjects representing the navigation tree
                    foreach (var itemNode in itemsArray)
                    {
                        if (itemNode is JsonObject itemObj)
                        {
                            int? objectId = itemObj["itemId"]?.GetValue<int?>();
                            int? parentId = itemObj["parentId"]?.GetValue<int?>();

                            if (objectId.HasValue && parentId.HasValue)
                            {
                                treeObjects[objectId.Value] = itemObj;
                                if (!childsIndex.ContainsKey(parentId.Value))
                                    childsIndex[parentId.Value] = new HashSet<int>();
                                childsIndex[parentId.Value].Add(objectId.Value);
                                parents[objectId.Value] = parentId.Value;
                            }
                        }
                    }

                    //Identify the items on root level (which have no parent in the result of get-items)                    
                    foreach (var parent in parents)
                    {
                        if (!treeObjects.ContainsKey(parent.Value))
                            rootItems.Add(parent.Key);
                    }

                    foreach (var rootItemId in rootItems) //Recursive load of items on root level
                    {
                        await LoadChildItems(sessionToken, null, treeObjects, childsIndex, rootItemId, objCollection, rootObjects);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load items for session {session} modified after {}", sessionToken, modifiedAfter.ToString());
                throw;
            }
            return maxChanged;
        }

        private async Task LoadColumnsAsync(NavigationType navigationType, ICResult? resultObject, JsonObject rsJsonDetails)
        {
            if (rsJsonDetails != null && resultObject != null &&
                rsJsonDetails.TryGetPropertyValue("columns", out var columns))
            {
                foreach (JsonNode? colJson in columns.AsArray())
                {
                    if (colJson != null)
                        resultObject.Columns.Add(JsonToICMapper.MapToICColumn(colJson));
                }
            }
        }

        private async Task LoadQueryDetailsAsync(ICQuery? query, JsonObject queryJsonDetails)
        {
            if (query != null && queryJsonDetails != null &&
                queryJsonDetails.TryGetPropertyValue("description", out var descriptionNode))
            {
                query.Description = descriptionNode?.GetValue<string>();
            }
        }

        private async Task LoadParamsAsync(ICQuery? query, JsonObject queryJsonDetails)
        {
            if (query != null && queryJsonDetails != null &&
                queryJsonDetails.TryGetPropertyValue("parameters", out var parameters))
            {
                foreach (var paramJson in parameters.AsArray())
                {
                    if (paramJson != null)
                        query.AddParameter(JsonToICMapper.MapToICParameter(query, paramJson));
                }
            }
        }

        private async Task LoadSortOrderAsync(ICQuery? query, JsonObject queryJsonDetails)
        {
            if (query != null && queryJsonDetails != null &&
                queryJsonDetails.TryGetPropertyValue("sortOrder", out var sortOrderColumns))
            {
                foreach (var sortOrderCol in sortOrderColumns.AsArray())
                {
                    if (sortOrderCol is JsonObject sortColObj &&
                        sortColObj.TryGetPropertyValue("name", out var sortColName) &&
                        sortColObj.TryGetPropertyValue("order", out var sortColOrder))
                    {
                        query.SortOrder[sortColName.GetValue<string>()] =
                            sortColOrder?.GetValue<string>() == ICConstants.SortOrderAsc;
                    }
                }
            }
        }

        private async Task<ICObject?> LoadObject(string sessionToken, JsonObject jsonObject, ICFolder folder,
            ObjectsCollection objCollection)
        {
            ObjType objType = ICObject.ParseObjectType(jsonObject["objectType"]!.GetValue<string>()); // Manually parse objectType
            ICObject? res = null;

            // Deserialize JSON to tree objects

            if (objType == ObjType.Result) // result
            {
                ICResult? rs = ICResult.CreateInstance(objCollection, folder, jsonObject);
                if (rs != null)
                {
                    rs.DetailsLoaded = false;
                    res = rs;
                }
            }
            else if (objType == ObjType.QueryInstant) // query
            {
                ICQuery? query = ICQuery.CreateInstance(objCollection, folder, jsonObject);
                if (query != null)
                {
                    query.DetailsLoaded = false;
                    res = query;
                }
            }
            else if (objType == ObjType.Folder) // folder
            {
                ICFolder? subFolder = ICFolder.CreateInstance(objCollection, folder, jsonObject);
                if (subFolder != null)
                {
                    subFolder.DetailsLoaded = false;
                    res = subFolder;
                }
            }
            return res;
        }

        private async Task<ICObject?> LoadItem(string sessionToken, JsonObject jsonObject, int itemId,
            ICFolder? parentFolder, ObjectsCollection objCollection)
        {
            try
            {
                ICObject? loadedItem = null;
                if (jsonObject.TryGetPropertyValue("itemType", out var itemType))
                {
                    string itemTypeStr = itemType?.ToString();
                    if (string.Equals(itemTypeStr, "EXECUTION", StringComparison.OrdinalIgnoreCase)) // execution
                    {
                        ICQueryExecution? exec = new ICQueryExecution(itemId, objCollection, parentFolder);
                        if (exec != null)
                        {
                            QueryStateType execState = QueryStateType.NOT_INITIALIZED;
                            if (Enum.TryParse<QueryStateType>(jsonObject["execState"]?.GetValue<string>() ?? string.Empty, out var state))
                            {
                                exec.ExecState = state;
                            }
                            if (jsonObject["attributes"] is JsonArray attrItemsArray)
                            {
                                exec.Attributes ??= new Dictionary<ExecAttType, string>();
                                foreach (var attrItem in attrItemsArray)
                                {
                                    if (attrItem is JsonObject attrItemVal &&
                                        attrItemVal.TryGetPropertyValue("name", out var attrName) &&
                                        attrItemVal.TryGetPropertyValue("value", out var attrValue))
                                    {
                                        exec.Attributes[ExecAttTypeExtensions.FromString(
                                            attrName?.GetValue<string>())] = attrValue?.GetValue<string>();
                                    }
                                }
                            }
                            loadedItem = exec;
                        }
                    }
                    else if (string.Equals(itemTypeStr, "RESULT", StringComparison.OrdinalIgnoreCase)) // result
                    {
                        ICResult? rs = new ICResult(itemId, objCollection, parentFolder);
                        if (rs != null)
                            loadedItem = rs;
                    }
                    else if (string.Equals(itemTypeStr, "QUERY", StringComparison.OrdinalIgnoreCase)) // query
                    {
                        ICQuery? query = new ICQuery(itemId, objCollection, parentFolder);
                        if (query != null)
                            loadedItem = query;
                    }
                    else if (string.Equals(itemTypeStr, "FOLDER", StringComparison.OrdinalIgnoreCase)) // folder
                    {
                        ICFolder? folder = new ICFolder(itemId, objCollection, parentFolder);
                        if (folder != null)
                            loadedItem = folder;
                    }

                    //Load general propertoes which are mandatory for all item types

                    if (loadedItem != null)
                    {
                        loadedItem.DetailsLoaded = false;
                        loadedItem.Name = jsonObject["name"]?.GetValue<string>() ?? string.Empty;
                        if (Enum.TryParse<LevelScope>(jsonObject["levelScope"]?.GetValue<string>() ?? string.Empty, out var levelScope))
                            loadedItem.LevelScope = levelScope;

                        //string datetimeformat = "yyyy-MM-ddTHH:mm:ss.ffffffZ";
                        string? createdAtStr = jsonObject.TryGetPropertyValue("createDatetime", out var createdAt) ?
                            createdAt?.GetValue<string>() : null;
                        if (!string.IsNullOrEmpty(createdAtStr) && createdAtStr != "null" &&
                            DateTime.TryParse(createdAtStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsedDateTime))
                            loadedItem.Created = parsedDateTime;
                    }
                }
                return loadedItem;
            }
            catch (Exception ex)
            {
                throw new DataProviderException($"Failed to load JSON object '{jsonObject.ToJsonString()}'",
                    ErrCodes.JsonParsingError, ex);
            }
        }

        private async Task LoadChildObjects(string sessionToken, ICFolder folder, bool recursive, ObjectsCollection objCollection)
        {
            try
            {
                string jsonResponse = await _restService.GetChildrenAsync(sessionToken, folder.Id);
                JsonObject jsonObject = JsonParsingUtility.ParseToJsonObject(jsonResponse);

                if (jsonObject?.TryGetPropertyValue("objects", out var objectsNode) == true &&
                    objectsNode is JsonArray objectsArray)
                {
                    foreach (var objNode in objectsArray)
                    {
                        if (objNode is JsonObject childObj)
                        {
                            var item = await LoadObject(sessionToken, childObj, folder, objCollection);
                            if (recursive && item is ICFolder subFolder)
                            {
                                await LoadChildObjects(sessionToken, subFolder, recursive, objCollection);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load children for folder ID {FolderId}", folder.Id);
                throw;
            }
        }

        private async Task LoadChildItems(string sessionToken, ICFolder? folder, Dictionary<int, JsonObject> items,
            Dictionary<int, HashSet<int>> childItems, int curId, ObjectsCollection objCollection, List<ICObject> rootObjects)
        {
            if (items.TryGetValue(curId, out JsonObject? childObj))
            {
                var icObject = await LoadItem(sessionToken, childObj, curId, folder, objCollection);
                if (folder == null) // if no parent, treat the oibject as a root item
                    rootObjects.Add(icObject);

                if (icObject is ICFolder subFolder && childItems.TryGetValue(curId, out var childIds))
                {
                    foreach (int childId in childIds)
                    {
                        await LoadChildItems(sessionToken, subFolder, items, childItems, childId, objCollection, rootObjects);
                    }
                }
            }
        }
    }
}
