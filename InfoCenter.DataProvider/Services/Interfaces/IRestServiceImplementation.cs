using InfoCenter.Common.Enums;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Models;


namespace InfoCenter.DataProvider.Services.Interfaces
{
    /// <summary>
    /// Defines REST API operations for interacting with InfoCenter objects such as folders, queries, and results.
    /// </summary>
    public interface IRestServiceImplementation
    {
        /// <summary>
        /// Authenticates a user and returns the session information as a JSON string.
        /// </summary>
        /// <param name="login">The user's login name.</param>
        /// <param name="pwd">The user's password.</param>
        /// <param name="tenant">The tenant code.</param>
        /// <returns>A JSON string containing session details.</returns>
        Task<string> LoginAsync(string login, string pwd, string tenant);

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
        Task<string> LoginDelegateAsync(
            string surrogateUserName,
            string surrogateUserPwd,
            string tenantCode,
            string aciService,
            string authProviderServiceUrl,
            string authProviderServiceUser,
            string authProviderServicePwd,
            Dictionary<string, string> claims);

        /// <summary>
        /// Logs out the user session associated with the provided session token.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        Task LogoutAsync(string sessionToken);

        /// <summary>
        /// Validates a session token by calling the set-instance-settings API.
        /// </summary>
        /// <param name="sessionToken">The session token to validate.</param>
        /// <returns>A task representing the asynchronous validation operation. Returns instance settings response with extensions and validation status.</returns>
        Task<ICInstanceSettings> ValidateSessionAsync(string sessionToken);

        /// <summary>
        /// Retrieves an InfoCenter object by its path.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="path">The object path.</param>
        /// <param name="isPathBaseUser">True if the path is relative to the user base.</param>
        /// <param name="isPathRelative">True if the path is relative.</param>
        /// <returns>A JSON string representing the object.</returns>
        Task<string> GetObjectByPath(string sessionToken, string path,
            bool isPathBaseUser, bool isPathRelative);

        /// <summary>
        /// Retrieves an InfoCenter object by its unique identifier.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="id">The object ID.</param>
        /// <returns>A JSON string representing the object.</returns>
        Task<string> GetObjectById(string sessionToken, int id);

        /// <summary>
        /// Create folder
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="parentFolderId">The ID of the target parent folder.</param>
        /// <param name="pathRelative">The name of the subfolder or a line of nested subfolders like 'folder1/folder2/folder3'.
        ///     The new folder name (first in the line) must not already exist as a name in the parent. 
        ///     Potential (single) leading or trailing '/' characters are ignored.</param>
        /// <returns>ID of the created folder</returns>
        Task<int> CreateFolderAsync(string sessionToken, int parentFolderId, string pathRelative);

        /// <summary>
        /// Retrieves child objects of a folder.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="folderId">The folder ID.</param>
        /// <returns>A JSON string containing child objects.</returns>
        Task<string> GetChildrenAsync(string sessionToken, int folderId);


        /// <summary>
        /// Retrieves the items of the navigation tree based on modification time threshold
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="scopes">List of scopes to be retrieved, <seealso cref="LevelScope"/> </param>
        /// <param name="staticData">Flag to retrieve static data (folders, queries, and InfoStore results)</param>
        /// <param name="dynamicData">Flag to retrieve dynamic data (results produced by ICS, query executions)</param>
        /// <param name="loadWorkSet"> Flag to retrieve work set of items (treeview, not archived)</param>
        /// <param name="loadArchiveSet"> Flag to retrieve archived items</param>
        /// <param name="modifiedAfter">Optionla threshold value for dynamic items.</param>
        /// <returns>The serialized tree items as a JSON string.</returns>
        Task<string> GetItemsAsync(string sessionToken, IEnumerable<LevelScope> scopes,
            bool staticData, bool dynamicData, bool loadWorkSet, bool loadArchiveSet, DateTime? modifiedAfter);


        /// <summary>
        /// Retrieves the metadata of a Query object, currently only parameters.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="queryId">The query ID in InfoCenter.</param>
        /// <returns>A JSON string with query metadata.</returns>
        Task<string> GetQueryAsync(string sessionToken, int queryId);

        /// <summary>
        /// Import the query object.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="targetFolderId">ID of the target folder for the query.</param>
        /// <param name="queryName">Name of the query</param>
        /// <param name="queryContent">Base64 content of the query.</param>
        /// <returns>ID of the imported query.</returns>
        Task<int> ImportQueryAsync(string sessionToken, int targetFolderId, string queryName, string queryContent);

        /// <summary>
        /// Remove the query object.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="queryId">ID of the query to be removed.</param>
        Task RemoveQueryAsync(string sessionToken, int queryId);

        /// <summary>
        /// Removes a result object 
        /// </summary>
        /// <param name="sessionToken">The session token</param>
        /// <param name="resultId">The ID of the result to remove</param>
        /// <returns>Empty response indicating success</returns>
        Task RemoveResultAsync(string sessionToken, int resultId);

        /// <summary>
        /// Restores an archived result using the restore-archived-result function of ICS
        /// </summary>
        /// <param name="sessionToken">The session token</param>
        /// <param name="execId">The ID of the execution to be restored from archive</param>
        /// <returns>Response with path information</returns>
        Task RestoreExecutionAsync(string sessionToken, int execId, string? restoreName = null);

        /// <summary>
        /// Permanently removes a result using remove-result function of ICS
        /// </summary>
        /// <param name="sessionToken">The session token</param>
        /// <param name="execId">The ID of the execution to remove</param>
        /// <param name="removeMode">Remove mode (Archive or Delete)</param>
        /// <returns>Empty response indicating success</returns>
        Task RemoveExecutionAsync(string sessionToken, int execId, RemoveType removeMode);

        /// <summary>
        /// Renames a result using rename-result function of ICS
        /// </summary>
        /// <param name="sessionToken">The session token</param>
        /// <param name="execId">The ID of the execution to rename</param>
        /// <param name="newName">The new name for the result</param>
        /// <returns>Response with old and new names</returns>
        Task<string> RenameExecutionAsync(string sessionToken, int execId, string newName);

        /// <summary>
        /// Save the attributes of the execution. Attributes are completely adjusted to the attributes parameter
        /// </summary>
        /// <param name="sessionToken"></param>
        /// <param name="execId">execution Id</param>
        /// <param name="userId">The user ID. Set to 0 to disable filtering by user ID.</param>
        /// <param name="attributes">optional attributes of the execution</param>
        /// <returns></returns>
        Task SetExecAttributesAsync(string sessionToken, int execId, int userId,
            Dictionary<ExecAttType, string>? attributes);

        /// <summary>
        /// Executes a query using the exec-query REST method.
        /// </summary>
        /// <param name="sessionToken">The session ID of the current user.</param>
        /// <param name="queryId">The query ID to execute.</param>
        /// <param name="isForCount">True to retrieve record count only; false to return a result set ID.</param>
        /// <param name="queryParams">Query parameters (key: parameter ID, value: parameter value).</param>
        /// <param name="sortColumnsAscending">Sorting preferences (key: column name, value: true = ascending).</param>
        /// <param name="notificationParams">Parameters for email notification. Not used here now, will be integrated after ICW-137</param>
        /// <param name="maxRecords">Max number of result records. If null use default limit of ICS server (1.000.000)</param>
        /// <returns>The ID of the result set or count, depending on <paramref name="isForCount"/>.</returns>
        Task<int> ExecuteQueryAsync(string sessionToken, int queryId, bool isForCount,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending,
            QueryNotificationParameters notificationParams, string? resultNameMatch = null,
            int? maxRecords = null, string ? dataContainer = null);

        /// <summary>
        /// Retrieves the current state of an asynchronous query execution request.
        /// </summary>
        /// <param name="sessionToken">The session ID of the current user.</param>
        /// <param name="execId">The ID of the query execution.</param>
        /// <returns>An <see cref="ICQueryExecution"/> object representing the current execution state.</returns>
        Task<ICQueryExecution> GetExecutionAsync(string sessionToken, int execId);

        /// <summary>
        /// Retrieves a filtered list of query execution records.
        /// </summary>
        /// <param name="sessionToken">The user's session token.</param>
        /// <param name="userId">The user ID. Set to 0 to disable filtering by user ID.</param>
        /// <param name="tenantCode">The tenant code. Use empty string to disable filtering.</param>
        /// <param name="login">The user login. Use empty string to disable filtering.</param>
        /// <param name="execStatesFilter">Filter of execution states. null = no filter</param>
        /// <param name="createdAfter">Filter by creation time in UTC time. null = no filter</param>
        /// <param name="changedAfter">Filter by change time in UTC time. null = no filter</param>
        /// <returns>A list of <see cref="ICQueryExecution"/> objects representing query executions.</returns>
        Task<IEnumerable<ICQueryExecution>> GetExecutionsAsync(string sessionToken, int userId, string tenantCode, string login,
            IEnumerable<QueryStateType>? execStatesFilter = null, DateTime? createdAfter = null, DateTime? changedAfter = null);

        /// <summary>
        /// Retrieves the result of a previously executed query.
        /// </summary>
        /// <param name="sessionToken">The session token.</param>
        /// <param name="id">ID of the result or query execution.</param>
        /// <param name="navigationType">Type of the ID to retrieve the result metadata for: Resiult or QueryExecution</param>
        /// <returns>The result metadata as a JSON string.</returns>
        Task<string> GetResultAsync(string sessionToken, int id, NavigationType navigationType);


        /// <summary>
        /// Creates a lookup object referenced by lookupEntityId.
        /// </summary>
        /// <param name="sessionToken">session id of current user</param>
        /// <param name="lookupEntId">The lookup id defined by Entity-ID and Entity-Field-IID within this entity. 
        ///     This is the Entity-ID part.</param>
        /// <param name="lookupEntFieldId">The lookup is defined by Entity-ID and Entity-Field-IID within this entity. 
        /// This is the Entity-Field-IID part</param>
        /// <param name="maxRecords">Then maximal number of records to be returned by response in lookupList</param>
        /// <param name="ct"></param>
        /// <returns>The lookup key and data list meta-data and its initial list of data</returns>
        Task<string> CreateLookupAsync(string sessionToken, int lookupEntId, int lookupEntFieldId,
            int maxRecords = 25);

        /// <summary>
        /// Gets the lookup data, returns its list of data"
        /// </summary>
        /// <param name="sessionToken">session id of current user</param>
        /// <param name="lookupObjectId">The ID of the lookup object created by create-lookup</param>
        /// <param name="recordIndex">The index the next chunk shall be returned, starting with zero (0)</param>
        /// <param name="maxRecords">Then maximal number of records to be returned by response</param>
        /// <param name="filters">List of filter key values. 
        ///     Attention! If a filterList is included (not null) the query will be executed anew!</param>
        /// <param name="ct"></param>
        /// <returns>List data from the lookup object</returns>
        Task<string> GetLookupAsync(string sessionToken, long lookupObjectId, int recordIndex,
            int maxRecords, IEnumerable<KeyValuePair<string, string>>? filterList);


        /// <summary>
        /// Release the lookup object and its system resources
        /// </summary>
        /// <param name="sessionToken">session id of current user</param>
        /// <param name="lookupObjectId">The ID of the lookup object created by create-lookup</param>
        /// <returns></returns>
        Task<string> ReleaseLookupAsync(string sessionToken, long lookupObjectId);
        
        
    }
}