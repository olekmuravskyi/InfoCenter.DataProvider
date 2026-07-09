using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;

namespace InfoCenter.DataProvider.Services.Interfaces
{
    public interface IDataProviderService
    {
        /// <summary>
        /// Create session with the specified parameters.
        /// </summary>
        /// <param name="login">User login</param>
        /// <param name="pwd">User password</param>
        /// <param name="tenant">Tenant code like "3910"</param>
        /// <param name="levelScopes">List of level scopes, <see cref="LevelScope"/></param>
        /// <returns>Session object with the session token created</returns>
        Task<Response<SessionDTO>> GetSession(string login, string pwd, string tenant,
            IEnumerable<LevelScope> levelScopes, CancellationToken cancellationToken = default);

        /// <summary>
        /// Validates an existing session token by calling ICS set-instance-settings API.
        /// This method no longer caches session data but validates the token on each call.
        /// </summary>
        /// <param name="sessionContext">Session context containing the token to validate</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Session validation response with minimal session information</returns>
        Task<Response<SessionDTO>> GetSession(SessionContextDTO sessionContext, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates a delegated session using external authentication provider (Keycloak/OIDC).
        /// This method delegates authentication to ICS using surrogate credentials and claims from the OIDC provider.
        /// </summary>
        /// <param name="surrogateUserName">Surrogate username for ICS authentication</param>
        /// <param name="surrogateUserPwd">Surrogate password for ICS authentication</param>
        /// <param name="tenantCode">Tenant code obtained from AuthProviderServiceTenantsUrl</param>
        /// <param name="aciService">ACI service identifier obtained from AuthProviderServiceTenantsUrl</param>
        /// <param name="authProviderServiceUrl">URL of the authentication provider service</param>
        /// <param name="authProviderServiceUser">Username for authentication provider service</param>
        /// <param name="authProviderServicePwd">Password for authentication provider service</param>
        /// <param name="claims">Dictionary of claims from OIDC Provider (Keycloak)</param>
        /// <param name="levelScopes">Level scopes for the session</param>
        /// <param name="cancellationToken">Optional cancellation token</param>
        /// <returns>A response containing the session details or an error message</returns>
        Task<Response<SessionDTO>> GetSessionDelegate(
            string surrogateUserName,
            string surrogateUserPwd,
            string tenantCode,
            string aciService,
            string authProviderServiceUrl,
            string authProviderServiceUser,
            string authProviderServicePwd,
            Dictionary<string, string> claims,
            IEnumerable<LevelScope> levelScopes,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Logout specified session
        /// </summary>
        /// <param name="sessionContext">Session context containing the token to logout</param>
        /// <param name="ct">CancellationToken</param>
        /// <returns>true if logout successful, false otherwise</returns>
        Task<Response<LogoutDTO>> LogoutAsync(SessionContextDTO sessionContext, CancellationToken ct = default);

        /// <summary>
        /// Get all static + dynamic navigation tree items using the provided session context.
        /// Session context contains both authentication and user information needed for navigation.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token, level scopes and user information</param>
        /// <param name="ct">CancellationToken</param>
        /// <returns>Navigation menu items</returns>
        Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenu(SessionContextDTO sessionContext, CancellationToken ct = default);

        /// <summary>
        /// Get all dynamic items of the navigation tree using the provided session context.
        /// Session context contains both authentication and user information needed for navigation.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token, level scopes and user information</param>
        /// <param name="startsWith">Filter of items starting with specified string. Ignored if empty</param>
        /// <param name="ct">CancellationToken</param>
        /// <returns>Dynamic navigation menu items</returns>
        Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuDynamicItems(
            SessionContextDTO sessionContext, string startsWith = "", CancellationToken ct = default);

        /// <summary>
        /// Retrieves a list of dynamic menu items changed after specified threshold using session context.
        /// Session context contains both authentication and user information needed for change tracking.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token, level scopes and user information</param>
        /// <param name="includeTypes">Types of navigation objects to include.</param>
        /// <param name="startsWith">Optional filter to match object names starting with this string.</param>
        /// <param name="ct">Optional cancellation token.</param>
        /// <returns>A response containing the list of navigation menu items.</returns>
        Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuDynamicChanges(
            SessionContextDTO sessionContext, IEnumerable<NavigationType> includeTypes,
            string startsWith = "", CancellationToken ct = default);

        /// <summary>
        /// Get all static items of the navigation tree using the provided session context.
        /// Session context contains both authentication and user information needed for navigation.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token, level scopes and user information</param>
        /// <param name="startsWith">Filter of items starting with specified string. Ignored if empty</param>
        /// <param name="ct">CancellationToken</param>
        /// <returns>Static navigation menu items</returns>
        Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuStaticItems(
            SessionContextDTO sessionContext, string startsWith = "", CancellationToken ct = default);

        /// <summary>
        /// Retrieves the navigation menu filtered by levelscopes, static/dynamic type, navigation type and startsWith string.
        /// Session context contains both authentication and user information needed for filtering.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token, level scopes and user information</param>
        /// <param name="includeTypes">Navigation tree types to be included</param>
        /// <param name="loadStatic">True to load static data</param>
        /// <param name="loadDynamic">True to load dynamic data</param>
        /// <param name="startsWith">Filter of items starting with specified string. Ignored if empty</param>
        /// <param name="ct">CancellationToken</param>
        /// <returns>Filtered navigation menu items</returns>
        Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuItems(
            SessionContextDTO sessionContext, IEnumerable<NavigationType> includeTypes,
            bool loadStatic, bool loadDynamic,
            string startsWith = "", CancellationToken ct = default);

        /// <summary>
        /// Retrieves a navigation menu item by ID and type.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="id">The object ID.</param>
        /// <param name="idNavigationType">The navigation type of the specified id</param>
        /// <param name="requestedNavigationType">The navigation type of the requested object
        ///     (Can differ from the idNavigationType. For example you can request result by execId</param>
        /// <returns>A response containing the navigation menu item.</returns>
        Task<Response<NavigationMenuItemDTO>> GetNavigationMenuItem(SessionContextDTO sessionContext,
            int id, NavigationType idNavigationType, NavigationType requestedNavigationType);

        /// <summary>
        /// Create a new subfolder from a folder with given ID. Or an entire linear path of subfolders.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="parentFolderId">The ID of the target parent folder</param>
        /// <param name="pathRelative">The name of the subfolder or a line of nested subfolders like 'folder1/folder2/folder3'. 
        ///     The new folder name (first in the line) must not already exist as a name in the parent. 
        ///     Potential (single) leading or trailing '/' characters are ignored.</param>
        /// <returns>The created folder object</returns>
        Task<Response<FolderDTO>> CreateFolderAsync(SessionContextDTO sessionContext, int parentFolderId, string pathRelative);

        /// <summary>
        /// Get folder by path. Using methods get-object-by-path and get-object
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="pathRelative">relative path</param>
        /// <returns></returns>
        Task<Response<FolderDTO>> GetFolderAsync(SessionContextDTO sessionContext, string pathRelative);

        /// <summary>
        /// Retrieves a query item.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="id">query id</param>
        /// <returns>Query item object</returns>
        Task<Response<QueryDTO>> GetQuery(SessionContextDTO sessionContext, int id);

        /// <summary>
        /// Retrieves a result item.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="id">result id, or query execution id, dependent on the <see cref="navigationType"/> parameter</param>
        /// <param name="idNavigationType">The navigation type of the specified id. Supported here: resultId or execId</param>
        /// <returns>Result metadata object</returns>
        Task<Response<ResultDTO>> GetResult(SessionContextDTO sessionContext, int id, NavigationType idNavigationType);

        /// <summary>
        /// Import query content
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="targetFolderId">ID of the target folder for the query</param>
        /// <param name="queryName">Name of the query</param>
        /// <param name="queryContent">Base64 content of the query</param>
        /// <return>The definition of the imported and loaded query</return>
        Task<Response<QueryDTO>> ImportQueryAsync(SessionContextDTO sessionContext, int targetFolderId,
            string queryName, string queryContent);

        /// <summary>
        /// Remove a query by its ID
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="queryId">ID of the query to remove</param>
        /// <returns></returns>
        Task<Response<object>> RemoveQueryAsync(SessionContextDTO sessionContext, int queryId);

        /// <summary>
        /// Remove a result by its ID
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="resultId">ID of the result to remove</param>
        /// <returns></returns>
        Task<Response<object>> RemoveResultAsync(SessionContextDTO sessionContext, int resultId);

        /// <summary>
        /// Remove execution (move to archive or permanently delete)
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="execId">Execution ID</param>
        /// <param name="removeMode">Remove mode (Archive or Delete)</param>
        /// <returns>Updated execution item or null if deleted</returns>
        Task<Response<QueryExecutionDTO>> RemoveExecutionAsync(SessionContextDTO sessionContext, int execId, RemoveType removeMode);

        /// <summary>
        /// Restore execution from archive
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="execId">Execution ID</param>
        /// <returns>Restored execution item</returns>
        Task<Response<QueryExecutionDTO>> RestoreExecutionAsync(SessionContextDTO sessionContext, int execId, string? restoreName = null);

        /// <summary>
        /// Rename item (supports results via ICS functions, executions via ResultService)
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="execId">Execution ID</param>
        /// <param name="newName">New name</param>
        /// <returns>Updated item</returns>
        Task<Response<QueryExecutionDTO>> RenameExecutionAsync(SessionContextDTO sessionContext, int execId, string newName);

        /// <summary>
        /// Save the attributes of the execution. Attributes are completely adjusted to the attributes parameter
        /// </summary>
        /// <param name="sessionToken"></param>
        /// <param name="execId">execution Id</param>
        /// <param name="attributes">optional attributes of the execution</param>
        /// <param name="ct"></param>
        /// <returns></returns>
        Task<Response<object>> SetExecAttributesAsync(SessionContextDTO sessionContext,
            int execId, Dictionary<ExecAttType, string> attributes, CancellationToken ct = default);

        /// <summary>
        /// Executes a query with result name matching using session context for authentication and user information.
        /// Session context contains both authentication and user information needed for query execution.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token and user information for query execution</param>
        /// <param name="queryId">Query ID</param>
        /// <param name="queryParams">Query parameters: key=parameterId, value = parameter value</param>
        /// <param name="sortColumnsAscending">Sort of columns: key=column name, value = ascending</param>
        /// <param name="maxRecords">Max number of result records. If null use default limit of ICS server (1.000.000)</param>
        /// <param name="notifyWhenFinished">If true, the current exection will send email notification when finished</param>
        /// <param name="mailNotifyThreshold">Send email only when query takes longer than this parameter, in milliseconds</param>
        /// <param name="mailRecipient">Recipient of the email</param>
        /// <param name="mailParameters">Additional mail parameters</param>
        /// <param name="resultNameMatch">Result name pattern</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>A response containing the execution state of the query</returns>
        Task<Response<QueryExecutionDTO>> ExecuteQuery(SessionContextDTO sessionContext, int queryId,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending, bool notifyWhenFinished, 
            int? maxRecords = null, int mailNotifyThreshold = 0, string? mailRecipient = null,
            Dictionary<string, string>? mailParameters = null, string? resultNameMatch = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets all archived items using session context for authentication and level scopes.
        /// Session context contains both authentication and user information needed for retrieving archived items.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token, level scopes and user information</param>
        /// <returns>List of archived items.</returns>
        Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetArchivedItemsAsync(SessionContextDTO sessionContext);


        /// <summary>
        /// Retrieves the state of a query execution.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="execId">The execution ID of the query.</param>
        /// <param name="ct">Optional cancellation token.</param>
        /// <returns>A response containing the query execution state.</returns>
        Task<Response<QueryExecutionDTO>> GetExecutionAsync(SessionContextDTO sessionContext, int execId, CancellationToken ct = default);

        /// <summary>
        /// Get execution states of a query filtered by provided user information and optionally by execution states or start time.
        /// Session context contains both authentication and user information needed for filtering executions.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token and user information for filtering executions</param>
        /// <param name="stateFilter">Query execution filter. If null: no filter</param>
        /// <param name="createdAfter">Query execution filter by create time. If null: no filter</param>
        /// <param name="changedAfter">Query execution filter by change time. If null: no filter</param>
        /// <param name="ct">Optional cancellation token.</param>
        /// <returns>Filtered query executions</returns>
        Task<Response<IEnumerable<QueryExecutionDTO>>> GetExecutionsAsync(SessionContextDTO sessionContext,
            IEnumerable<QueryStateType>? stateFilter = null,
            DateTime? createdAfter = null, DateTime? changedAfter = null,
            CancellationToken ct = default);

        /// <summary>
        /// Creates a lookup object referenced by lookupEntityId.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="queryId">Query ID for the lookup</param>
        /// <param name="lookupEntityId">The lookup is defined by Entity-ID and Entity-Field-IID within this entity. 
        ///     This is the Entity-ID part.</param>
        /// <param name="lookupEntityFieldId">The lookup is defined by Entity-ID and Entity-Field-IID within this entity. 
        /// This is the Entity-Field-IID part</param>
        /// <param name="maxRecords">Then maximal number of records to be returned by response in lookupList</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>The lookup key and data list meta-data and its initial list of data</returns>
        Task<Response<LookupDTO>> CreateLookup(SessionContextDTO sessionContext, int queryId, int lookupEntityId,
            int lookupEntityFieldId, int maxRecords = 25, CancellationToken ct = default);

        /// <summary>
        /// Gets the lookup data, returns its list of data"
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <param name="queryId">Query ID for the lookup</param>
        /// <param name="lookupId">The ID of the lookup object created by create-lookup</param>
        /// <param name="recordIndex">The index the next chunk shall be returned, starting with zero (0)</param>
        /// <param name="maxRecords">Then maximal number of records to be returned by response</param>
        /// <param name="filters">List of filter key values. 
        ///     Attention! If a filterList is included (not null) the query will be executed anew!</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>List data from the lookup object</returns>
        Task<Response<LookupListDTO>> GetLookupList(SessionContextDTO sessionContext, int queryId, long lookupId, int recordIndex = 0,
            int maxRecords = 50, Dictionary<string, string>? filters = null, CancellationToken ct = default);

        /// <summary>
        /// Retrieves all entities grouped by their prefix.
        /// </summary>
        /// <param name="sessionContext">Session context containing session token for authentication</param>
        /// <returns>A task that represents the asynchronous operation. 
        ///   The task result contains a generic response with all entities grouped.</returns>
        
    }
}