using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Models;

namespace InfoCenter.DataProvider.Repositories.Interfaces
{
    public struct GetItemsResult
    {
        public IEnumerable<ICObject> Objects;
        public DateTime? MaxChangeDate;
    }

    public interface IICObjectsRepository
    {

        /// <summary>
        /// Get the filtered list of runtime objects of the user for the specified root folder
        /// </summary>
        /// <param name="token">ICS session token</param>
        /// <param name="rootFolderId" >ID of user's root folder retrieved from ICUserSession.UserRootFolderId</param>
        /// <param name="objectTypes">Types filter of items to be retrieved. Null = no filter</param>
        /// <param name="startsWith">Filter by object name with specified parameter value, "" means no filter </param>
        /// <seealso cref="InfoCenter.Common.ICSObjects.ICUserSession"/>
        /// <returns>List of ICObject items</returns>
        Task<GetItemsResult> GetICObjects(string token, IEnumerable<LevelScope> levelScopes,
            bool loadStatic, bool loadDynamic, bool loadWorkSet, bool loadArchiveSet, DateTime? modifiedAfter,
            IEnumerable<NavigationType>? objectTypes = null, string startsWith = "");


        /// <summary>
        /// Create folder
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="parentFolderId">The ID of the target parent folder.</param>
        /// <param name="pathRelative">The name of the subfolder or a line of nested subfolders like 'folder1/folder2/folder3'.
        ///     The new folder name (first in the line) must not already exist as a name in the parent. 
        ///     Potential (single) leading or trailing '/' characters are ignored.</param>
        /// <returns>ID of the created folder</returns>
        Task<ICFolder?> CreateFolderAsync(string sessionToken, int parentFolderId, string pathRelative);


        /// <summary>Get folder by path. Using methods get-object-by-path and get-object</summary>
        /// <param name="sessionToken">The session token</param>
        /// <param name="pathRelative">relative path</param>
        /// <returns>The folder details</returns>
        Task<ICFolder?> GetFolderAsync(string sessionToken, string pathRelative);


        /// <summary>
        /// Get and load details of the object, like parameters, columns, etc
        /// </summary>
        /// <param name="token">ICS session token</param>
        /// <param name="queryId">ID of the query object</param>
        /// <seealso cref="InfoCenter.Common.ICSObjects.ICUserSession"/>
        /// <returns>Query object</returns>
        Task<ICQuery?> GetQueryDetails(string token, int queryId);


        /// <summary>
        /// Get and load result of the object, by resultId or execId
        /// </summary>
        /// <param name="token">ICS session token</param>
        /// <param name="id">resultId or execId</param>
        /// <param name="navigationType">The type of the requested ID: Result or QueryExecution, see <see cref="NavigationType"/></param>
        /// <returns>Result metadata object</returns>
        Task<ICResult?> GetResultDetails(string token, int id, NavigationType navigationType);


        /// <summary>
        /// Import query content
        /// </summary>
        /// <param name="sessionToken">ICS session token</param>
        /// <param name="targetFolderId">ID of the target folder for the query</param>
        /// <param name="queryName">Name of the query</param>
        /// <param name="queryContent">Base64 content of the query</param>
        /// <returns>ID of the imported query</returns>
        Task<int> ImportQueryAsync(string sessionToken, int targetFolderId, string queryName, string queryContent);


        /// <summary>
        /// Remove the query
        /// </summary>
        /// <param name="sessionToken"></param>
        /// <param name="queryId">Id of the query to be removed</param>
        /// <returns>Task representing the operation</returns>
        Task RemoveQueryAsync(string sessionToken, int queryId);

        /// <summary>
        /// Removes a result object 
        /// </summary>
        /// <param name="sessionToken">The session token</param>
        /// <param name="resultId">The ID of the result to remove</param>
        /// <returns>Task representing the operation</returns>
        Task RemoveResultAsync(string sessionToken, int resultId);

        /// <summary>
        /// Removes a query execution using remove-query-state function of ICS
        /// </summary>
        /// <param name="sessionToken">Session token</param>
        /// <param name="execId">ID of the query execution to remove</param>
        /// <returns>Task representing the operation</returns>
        Task RemoveExecutionAsync(string sessionToken, int execId, RemoveType removeMode);

        /// <summary>
        /// Restores an archived query execution using restore-archived-execution function of ICS
        /// </summary>
        /// <param name="sessionToken">Session token</param>
        /// <param name="execId">ID of the query execution to restore</param>
        /// <returns>Task representing the operation</returns>
        Task RestoreExecutionAsync(string sessionToken, int execId, string? restoreName = null);

        /// <summary>
        /// Renames a query execution using rename-execution function of ICS
        /// </summary>
        /// <param name="sessionToken">Session token</param>
        /// <param name="execId">ID of the query execution to rename</param>
        /// <param name="newName">New name for the execution</param>
        /// <returns>Task representing the operation</returns>
        Task<string> RenameExecutionAsync(string sessionToken, int execId, string newName);


        /// <summary>
        /// Set attributes of the execution
        /// </summary>
        /// <param name="sessionToken">Session token</param>
        /// <param name="execId">ID of the execution</param>
        /// <param name="userId">ID of the user of the query execution</param>
        /// <param name="attributes">attributes to be saved for the execution</param>
        /// <returns></returns>
        Task SetExecAttributesAsync(string sessionToken, int execId, 
            int userId, Dictionary<ExecAttType, string>? attributes);


        /// <summary>
        /// Start asynchronous execution of a query
        /// </summary>
        /// <param name="token">session id of current user</param>
        /// <param name="queryId">Query ID</param>
        /// <param name="queryParams">Query parameters: key=parameterId, value = parameter value</param>
        /// <param name="sortColumnsAscending">Sort of columns: key=column name, value = ascending</param>
        /// <param name="maxRecords">Max number of result records. If null use default limit of ICS server (1.000.000)</param>
        /// <returns>The ID of the query execution: execId</returns>
        Task<int> ExecuteQueryAsync(string token, int queryId,
           Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending,
           QueryNotificationParameters notificationParams, string? resultNameMatch = null, 
           int? maxRecords = null, string? dataContainer = null);

        /// <summary>
        /// Get execution state of a query.
        /// </summary>
        /// <param name="token">Session token of current user</param>
        /// <param name="execId">The ID of the query execution</param>
        /// <returns>Query execution details</returns>
        Task<ICQueryExecution> GetExecutionAsync(string token, int execId);

        /// <summary>
        /// Get all query execution states filtered by specified parameters
        /// </summary>
        /// <param name="token">session</param>
        /// <param name="userId">USer ID. 0 = no filter</param>
        /// <param name="tenantCode">Tenant code. "" = no filter</param>
        /// <param name="login">User login. "" = no filter</param>
        /// <param name="execStatesFilter">Filter of execution states. null = no filter</param>
        /// <param name="createdAfter">Filter by creation time in UTC time. null = no filter</param>
        /// <param name="changedAfter">Filter by change time in UTC time. null = no filter</param>
        /// <returns>List of query state executions</returns>
        Task<IEnumerable<ICQueryExecution>> GetExecutionsAsync(string token, int userId, string tenantCode, 
            string login, IEnumerable<QueryStateType>? execStatesFilter = null, 
            DateTime? createdAfter = null, DateTime? changedAfter = null);



        /// <summary>
        /// Creates a lookup object referenced by lookupEntityId.
        /// </summary>
        /// <param name="token">session id of current user</param>
        /// <param name="query">Query the lookup is loaded for</param>
        /// <param name="lookupEntityId">The lookup is defined by Entity-ID and Entity-Field-IID within this entity. 
        ///     This is the Entity-ID part.</param>
        /// <param name="lookupEntityFieldId">The lookup is defined by Entity-ID and Entity-Field-IID within this entity. 
        ///     This is the Entity-Field-IID part</param>
        /// <param name="maxRecords">Then maximal number of records to be returned by response in lookupList</param>
        /// <returns>The lookup key and data list meta-data and its initial list of data</returns>
        Task<ICLookup?> CreateLookup(string token, ICQuery? query, int lookupEntityId,
            int lookupEntityFieldId, int maxRecords = 25);


        /// <summary>
        /// Gets the lookup data, returns its list of data.
        /// </summary>
        /// <param name="token">session id of current user</param>
        /// <param name="query">Query the lookup is loaded for</param>
        /// <param name="lookupId">The ID of the lookup object created by create-lookup</param>
        /// <param name="recordIndex">The index the next chunk shall be returned, starting with zero (0)</param>
        /// <param name="maxRecords">Then maximal number of records to be returned by response</param>
        /// <param name="filters">List of filter key values. 
        ///     Attention! If a filterList is included (not null) the query will be executed anew!</param>
        /// <returns>List data from the lookup object</returns>
        Task<ICLookup?> GetLookupList(string token, ICQuery? query, long lookupId, int recordIndex = 0,
            int maxRecords = 50, Dictionary<string, string>? filters = null);


    }
}
