using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Helpers;
using InfoCenter.Common.ICSObjects;
using InfoCenter.Common.Models;
using InfoCenter.DataProvider.Models;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Schema;

namespace InfoCenter.DataProvider.Services.Rest
{
    /// <summary>
    /// Provides core data access operations for InfoCenter via REST APIs.
    /// Session handling has been simplified to eliminate caching - all session validation 
    /// is performed through ICS set-instance-settings API calls.
    /// </summary>
    public class RestDataProviderService : IDataProviderService
    {
        private readonly IICUsersRepository _userRepo;
        private readonly IICObjectsRepository _objectsRepository;
        private readonly ILogger<RestDataProviderService> _logger;
        private readonly NavigationMenuHelper _navigationMenuHelper;
        private readonly IQueryExecStateNotifier _queryStateNotifier;
        private readonly IDynamicChangeNotifier _dynChangeNotifier;
        private readonly IPollTasksService _pollTaskService;
        private readonly string _dataContainerSchemaPath;
        private JSchema? _dataContainerSchema; // Cached schema

        private ICQuery? _currentLookupQuery;
        private readonly static object _lock = new();

        private readonly MetaDataHelper _metaDataHelper = MetaDataHelper.GetInstance();

        /// <summary>
        /// Initializes a new instance of the RestDataProviderService.
        /// Session caching dependencies have been removed in favor of direct ICS validation.
        /// </summary>
        /// <param name="userRepo">Repository for InfoCenter users</param>
        /// <param name="objectsRepository">Repository for InfoCenter objects</param>
        /// <param name="metadataRepository">Repository for metadata operations</param>
        /// <param name="logger">Logger instance</param>
        /// <param name="pollTaskService">Service for polling task management</param>
        /// <param name="queryStateNotifier">Query state notification service</param>
        /// <param name="dynamicChangeNotifier">Dynamic change notification service</param>
        /// <param name="dataContainerSchemaPath">Path to data container schema for validation</param>
        public RestDataProviderService(
            IICUsersRepository userRepo,
            IICObjectsRepository objectsRepository,
            ILogger<RestDataProviderService> logger,
            IPollTasksService pollTaskService,
            IQueryExecStateNotifier queryStateNotifier,
            IDynamicChangeNotifier dynamicChangeNotifier,
            string dataContainerSchemaPath)
        {
            _userRepo = userRepo;
            _objectsRepository = objectsRepository;
            _logger = logger;
            _pollTaskService = pollTaskService;
            _queryStateNotifier = queryStateNotifier;
            _dynChangeNotifier = dynamicChangeNotifier;
            _navigationMenuHelper = new NavigationMenuHelper(_logger);
            _currentLookupQuery = null;
            _dataContainerSchemaPath = dataContainerSchemaPath;
            LoadDataContainerSchema();
        }

        #region Datacontainer schema validation

        /// <summary>
        /// Loads the data container schema for validation purposes.
        /// </summary>
        private void LoadDataContainerSchema()
        {
            try
            {
                if (!string.IsNullOrEmpty(_dataContainerSchemaPath) && File.Exists(_dataContainerSchemaPath))
                {
                    string schemaJson = File.ReadAllText(_dataContainerSchemaPath);
                    _dataContainerSchema = JSchema.Parse(schemaJson);
                    _logger.LogDebug($"DataContainer schema loaded from: {_dataContainerSchemaPath}");
                }
                else
                {
                    _logger.LogWarning($"DataContainer schema file not found at: {_dataContainerSchemaPath}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to load DataContainer schema from: {_dataContainerSchemaPath}");
                _dataContainerSchema = null;
            }
        }

        /// <summary>
        /// Validates data container JSON against the loaded schema.
        /// </summary>
        /// <param name="dataContainer">Data container JSON to validate</param>
        /// <returns>True if valid or validation is skipped, false if validation fails</returns>
        private bool ValidateDataContainer(string? dataContainer)
        {
            // Null is explicitly allowed (optional parameter)
            if (string.IsNullOrEmpty(dataContainer))
            {
                return true;
            }

            // If no schema is loaded, skip validation but log warning
            if (_dataContainerSchema == null)
            {
                _logger.LogWarning("DataContainer schema not available - skipping validation");
                return true;
            }

            try
            {
                // Parse the JSON string
                JObject dataContainerJson = JObject.Parse(dataContainer);

                // Validate against schema
                IList<string> validationErrors = new List<string>();
                bool isValid = dataContainerJson.IsValid(_dataContainerSchema, out validationErrors);

                if (!isValid)
                {
                    string errorMessage = $"DataContainer validation failed: {string.Join(", ", validationErrors)}";
                    _logger.LogWarning(errorMessage);
                    return false;
                }

                _logger.LogDebug("DataContainer validation passed");
                return true;
            }
            catch (JsonReaderException ex)
            {
                string errorMessage = $"DataContainer contains invalid JSON: {ex.Message}";
                _logger.LogWarning(ex, errorMessage);
                return false;
            }
            catch (Exception ex)
            {
                string errorMessage = $"DataContainer validation error: {ex.Message}";
                _logger.LogError(ex, errorMessage);
                return false;
            }
        }

        #endregion

        #region Session management methods

        /// <summary>
        /// Creates a new session by authenticating with ICS and returns session information.
        /// This method no longer caches session data but returns basic session information.
        /// </summary>
        /// <param name="login">The user's login name.</param>
        /// <param name="pwd">The user's password.</param>
        /// <param name="tenant">The tenant identifier.</param>
        /// <param name="levelScopes">Level scopes for the session</param>
        /// <param name="ct">Optional cancellation token.</param>
        /// <returns>A response containing the session details or an error message.</returns>
        public async Task<Response<SessionDTO>> GetSession(string login, string pwd, string tenant,
            IEnumerable<LevelScope> levelScopes, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(login))
                return Response<SessionDTO>.ErrorResponse("Invalid login provided.");

            try
            {
                ICUserSession? userSession = await _userRepo.GetSession(login, pwd, tenant);

                // Convert to DTO without caching
                var sessionDTO = UserHelper.GetInstance().ProcessUserSession(userSession);

                // Note: We no longer cache the session or track it persistently
                // The consumer must maintain session context and pass it with each request
                var sessionContextDTO = new SessionContextDTO();
                sessionContextDTO.SessionToken = sessionDTO.SessionToken;
                sessionContextDTO.LevelScopes = sessionDTO.LevelScopes;
                sessionContextDTO.LastDynamicChangeTime = sessionDTO.LastDynamicChangeTime;
                //Add every new session to list of tracked sessions
                _pollTaskService.AddTrackedSession(sessionContextDTO, null);

                // Restore running queries for this user session
                await RestoreRunningQueriesForSession(sessionContextDTO, sessionDTO.UserId, sessionDTO.TenantCode, sessionDTO.Login);

                return Response<SessionDTO>.SuccessResponse(sessionDTO);
            }
            catch (Exception ex)
            {
                return ResponseFromException<SessionDTO>(ex, "Login error");
            }
        }

        /// <summary>
        /// Validates an existing session token by calling ICS set-instance-settings API.
        /// This method replaces session caching with direct validation against ICS.
        /// </summary>
        /// <param name="sessionContext">Session context containing the token to validate</param>
        /// <param name="cancellationToken">Optional cancellation token.</param>
        /// <returns>A response containing session validation result.</returns>
        public async Task<Response<SessionDTO>> GetSession(SessionContextDTO sessionContext, CancellationToken cancellationToken = default)
        {
            if (sessionContext?.SessionToken == null || string.IsNullOrWhiteSpace(sessionContext.SessionToken))
                return Response<SessionDTO>.ErrorResponse("Invalid session token provided.");

            try
            {
                // Validate session using ICS set-instance-settings API
                var validationResponse = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);

                if (!validationResponse.IsValid)
                    return Response<SessionDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                // Return minimal session info since we're not caching anymore
                var sessionDTO = new SessionDTO
                {
                    SessionToken = sessionContext.SessionToken,
                    UserId = sessionContext.UserId,
                    TenantCode = sessionContext.TenantCode,
                    Login = sessionContext.Login
                };

                return Response<SessionDTO>.SuccessResponse(sessionDTO);
            }
            catch (Exception ex)
            {
                return ResponseFromException<SessionDTO>(ex, "Session validation error");
            }
        }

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
        /// <param name="ct">Optional cancellation token</param>
        /// <returns>A response containing the session details or an error message</returns>
        public async Task<Response<SessionDTO>> GetSessionDelegate(
            string surrogateUserName,
            string surrogateUserPwd,
            string tenantCode,
            string aciService,
            string authProviderServiceUrl,
            string authProviderServiceUser,
            string authProviderServicePwd,
            Dictionary<string, string> claims,
            IEnumerable<LevelScope> levelScopes,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(surrogateUserName))
                return Response<SessionDTO>.ErrorResponse("Invalid surrogate username provided.");
            if (string.IsNullOrWhiteSpace(tenantCode))
                return Response<SessionDTO>.ErrorResponse("Invalid tenant code provided.");
            if (claims == null || claims.Count == 0)
                return Response<SessionDTO>.ErrorResponse("Invalid claims provided.");

            try
            {
                ICUserSession? userSession = await _userRepo.GetSessionDelegate(
                    surrogateUserName,
                    surrogateUserPwd,
                    tenantCode,
                    aciService,
                    authProviderServiceUrl,
                    authProviderServiceUser,
                    authProviderServicePwd,
                    claims);

                // Convert to DTO without caching
                var sessionDTO = UserHelper.GetInstance().ProcessUserSession(userSession);

                // Create session context for tracking
                var sessionContextDTO = new SessionContextDTO
                {
                    SessionToken = sessionDTO.SessionToken,
                    LevelScopes = levelScopes?.ToList() ?? sessionDTO.LevelScopes,
                    LastDynamicChangeTime = sessionDTO.LastDynamicChangeTime,
                    UserId = sessionDTO.UserId,
                    TenantCode = sessionDTO.TenantCode,
                    Login = sessionDTO.Login
                };

                // Add to tracked sessions
                _pollTaskService.AddTrackedSession(sessionContextDTO, null);

                // Restore running queries for this user session
                await RestoreRunningQueriesForSession(sessionContextDTO, sessionDTO.UserId, sessionDTO.TenantCode, sessionDTO.Login);

                return Response<SessionDTO>.SuccessResponse(sessionDTO);
            }
            catch (Exception ex)
            {
                return ResponseFromException<SessionDTO>(ex, "Delegated login error");
            }
        }

        /// <summary>
        /// Logs out the specified session by calling ICS logout API.
        /// No cache cleanup is needed since sessions are no longer cached.
        /// </summary>
        /// <param name="sessionContext">Session context containing the token to logout</param>
        /// <param name="ct">Optional cancellation token</param>
        /// <returns>Logout operation result</returns>
        public async Task<Response<LogoutDTO>> LogoutAsync(SessionContextDTO sessionContext, CancellationToken ct = default)
        {
            if (sessionContext?.SessionToken == null || sessionContext.SessionToken.Length <= 0)
                return Response<LogoutDTO>.ErrorResponse("Invalid session token provided.");

            try
            {
                // Remove from tracked sessions
                _pollTaskService.RemoveTrackedSessions(new List<string> { sessionContext.SessionToken });

                // Call ICS logout directly - no cache cleanup needed
                await _userRepo.LogoutAsync(sessionContext.SessionToken);

                return Response<LogoutDTO>.SuccessResponse(new LogoutDTO
                {
                    LoggedOut = true,
                    SessionId = sessionContext.SessionToken
                });
            }
            catch (HttpRequestException httpExc)
            {
                return ResponseFromException<LogoutDTO>(httpExc, "Logout error");
            }
            catch (Exception ex)
            {
                return ResponseFromException<LogoutDTO>(ex, $"Logout error");
            }
        }

        /// <summary>
        /// Restores running query executions for a user when a new session is created
        /// </summary>
        /// <param name="token">Session token</param>
        /// <param name="userId">User ID</param>
        /// <param name="tenantCode">Tenant code</param>
        /// <param name="login">User login</param>
        private async Task RestoreRunningQueriesForSession(SessionContextDTO sessionContextDTO, int userId, string tenantCode, string login)
        {
            try
            {
                // Get all running query executions for this user
                var runningQueries = await _objectsRepository.GetExecutionsAsync(sessionContextDTO.SessionToken, userId, tenantCode, login,
                    new List<QueryStateType> { QueryStateType.EXECUTING });

                var activeQueries = runningQueries.Where(q =>
                    q.State == QueryStateType.EXECUTING ||
                    q.State == QueryStateType.NOT_INITIALIZED ||
                    q.State == QueryStateType.WAITING);

                foreach (var query in activeQueries)
                {
                    // Restore QueryNotificationParameters from dataContainer if it exists
                    QueryNotificationParameters? notificationParams = null;
                    if (!string.IsNullOrEmpty(query.DataContainer))
                    {
                        try
                        {
                            notificationParams = System.Text.Json.JsonSerializer.Deserialize<QueryNotificationParameters>(query.DataContainer);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning($"Failed to deserialize notification parameters for query execution {query.Id}: {ex.Message}");
                        }
                    }

                    // Add to polling service
                    _pollTaskService.AddQueryExecution(query.Id, sessionContextDTO, query.State, notificationParams);
                }

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug($"Restored {activeQueries.Count()} running queries for user {login} in session {sessionContextDTO.SessionToken}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error restoring running queries for user {login} in session {sessionContextDTO.SessionToken}");
            }
        }


        #endregion

        #region Navigation Menu methods

        /// <summary>
        /// Retrieves a navigation menu item by ID and type using session context for authentication.
        /// Session validation is performed on each call instead of relying on cached data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and user information</param>
        /// <param name="id">The object ID</param>
        /// <param name="idNavigationType">The navigation type of the specified id</param>
        /// <param name="requestedNavigationType">The navigation type of the requested object</param>
        /// <returns>A response containing the navigation menu item</returns>
        public async Task<Response<NavigationMenuItemDTO>> GetNavigationMenuItem(SessionContextDTO sessionContext,
            int id, NavigationType idNavigationType, NavigationType requestedNavigationType)
        {
            if (id <= 0)
                return Response<NavigationMenuItemDTO>.ErrorResponse("Invalid ID provided.");

            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<NavigationMenuItemDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                ICObject? obj = null;
                if (requestedNavigationType == NavigationType.Result)
                {
                    obj = await _objectsRepository.GetResultDetails(sessionContext.SessionToken, id, idNavigationType).ConfigureAwait(false);
                }
                else if (requestedNavigationType == NavigationType.Query && idNavigationType == NavigationType.Query)
                {
                    obj = await _objectsRepository.GetQueryDetails(sessionContext.SessionToken, id).ConfigureAwait(false);
                }
                else if (requestedNavigationType == NavigationType.QueryExecution
                    && idNavigationType == NavigationType.QueryExecution)
                {
                    obj = await _objectsRepository.GetExecutionAsync(sessionContext.SessionToken, id).ConfigureAwait(false);
                }
                else
                {
                    return Response<NavigationMenuItemDTO>.ErrorResponse(
                        $"Unsupported combination of idNavigationType={idNavigationType} " +
                        $"and requestedNavigationType={requestedNavigationType}");
                }

                if (obj == null)
                    return Response<NavigationMenuItemDTO>.ErrorResponse(
                        $"Item not found by idNavigationType={idNavigationType}, " +
                        $"requestedNavigationType={requestedNavigationType} and id={id}");

                NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO(obj);
                return Response<NavigationMenuItemDTO>.SuccessResponse(nmiDTO);
            }
            catch (Exception ex)
            {
                return ResponseFromException<NavigationMenuItemDTO>(ex, "Error fetching navigation menu item");
            }
        }

        /// <summary>
        /// Creates a folder using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="parentFolderId">The ID of the parent folder</param>
        /// <param name="pathRelative">The relative path for the new folder</param>
        /// <returns>The created folder information</returns>
        public async Task<Response<FolderDTO>> CreateFolderAsync(SessionContextDTO sessionContext, int parentFolderId, string pathRelative)
        {
            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<FolderDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var createdFolder = await _objectsRepository.CreateFolderAsync(sessionContext.SessionToken, parentFolderId, pathRelative);
                if (createdFolder != null)
                {
                    NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO(createdFolder);
                    return Response<FolderDTO>.SuccessResponse(nmiDTO as FolderDTO);
                }
                else
                {
                    return Response<FolderDTO>.ErrorResponse(
                       $"Error creating folder for path '{pathRelative}'");
                }
            }
            catch (Exception ex)
            {
                return ResponseFromException<FolderDTO>(ex, "Error creating folder");
            }
        }

        /// <summary>
        /// Retrieves a folder by path using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="pathRelative">The relative path of the folder</param>
        /// <returns>The folder information</returns>
        public async Task<Response<FolderDTO>> GetFolderAsync(SessionContextDTO sessionContext, string pathRelative)
        {
            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<FolderDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var folder = await _objectsRepository.GetFolderAsync(sessionContext.SessionToken, pathRelative);
                if (folder != null)
                {
                    NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO(folder);
                    return Response<FolderDTO>.SuccessResponse(nmiDTO as FolderDTO);
                }
                else
                {
                    return Response<FolderDTO>.ErrorResponse(
                       $"Error retrieving folder for path '{pathRelative}'");
                }
            }
            catch (Exception ex)
            {
                return ResponseFromException<FolderDTO>(ex, "Error fetching folder");
            }
        }

        /// <summary>
        /// Retrieves a query by ID using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="id">The query ID</param>
        /// <returns>The query information</returns>
        public async Task<Response<QueryDTO>> GetQuery(SessionContextDTO sessionContext, int id)
        {
            if (id <= 0)
                return Response<QueryDTO>.ErrorResponse("Invalid ID provided.");

            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var obj = await _objectsRepository.GetQueryDetails(sessionContext.SessionToken, id).ConfigureAwait(false);
                if (obj == null)
                    return Response<QueryDTO>.ErrorResponse($"Query not found by id={id}");

                NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO(obj);
                return Response<QueryDTO>.SuccessResponse(nmiDTO as QueryDTO);
            }
            catch (Exception ex)
            {
                return ResponseFromException<QueryDTO>(ex, "Error fetching query");
            }
        }

        /// <summary>
        /// Imports a query using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="targetFolderId">The target folder ID</param>
        /// <param name="queryName">The query name</param>
        /// <param name="queryContent">The query content</param>
        /// <returns>The imported query information</returns>
        public async Task<Response<QueryDTO>> ImportQueryAsync(SessionContextDTO sessionContext,
            int targetFolderId, string queryName, string queryContent)
        {
            if (targetFolderId <= 0)
                return Response<QueryDTO>.ErrorResponse("Invalid targetFolderId provided.");

            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var queryId = await _objectsRepository.ImportQueryAsync(sessionContext.SessionToken, targetFolderId,
                    queryName, queryContent).ConfigureAwait(false);
                if (queryId <= 0)
                    return Response<QueryDTO>.ErrorResponse(
                        $"Query import failed for query '{queryName}'");
                else
                    return await GetQuery(sessionContext, queryId);
            }
            catch (Exception ex)
            {
                return ResponseFromException<QueryDTO>(ex, "Error importing query");
            }
        }

        /// <summary>
        /// Removes a query using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="queryId">The query ID to remove</param>
        /// <returns>The operation result</returns>
        public async Task<Response<object>> RemoveQueryAsync(SessionContextDTO sessionContext, int queryId)
        {
            if (queryId <= 0)
                return Response<object>.ErrorResponse("Invalid queryId provided.");

            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<object>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                await _objectsRepository.RemoveQueryAsync(sessionContext.SessionToken, queryId);
                return Response<object>.SuccessResponse("Query removed successfully.");
            }
            catch (Exception ex)
            {
                return ResponseFromException<object>(ex, "Error fetching result");
            }
        }

        /// <summary>
        /// Removes a result using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="resultId">The result ID to remove</param>
        /// <returns>The operation result</returns>
        public async Task<Response<object>> RemoveResultAsync(SessionContextDTO sessionContext, int resultId)
        {
            if (resultId <= 0)
                return Response<object>.ErrorResponse("Invalid resultId provided.");

            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<object>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                await _objectsRepository.RemoveResultAsync(sessionContext.SessionToken, resultId);
                return Response<object>.SuccessResponse("Result removed successfully.");
            }
            catch (Exception ex)
            {
                return ResponseFromException<object>(ex, "Error removing result");
            }
        }

        /// <summary>
        /// Retrieves a result by ID using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="id">The result or execution ID</param>
        /// <param name="navigationType">The navigation type</param>
        /// <returns>The result information</returns>
        public async Task<Response<ResultDTO>> GetResult(SessionContextDTO sessionContext, int id, NavigationType navigationType)
        {
            if (id <= 0)
                return Response<ResultDTO>.ErrorResponse("Invalid ID provided.");

            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<ResultDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var obj = await _objectsRepository.GetResultDetails(sessionContext.SessionToken,
                    id, navigationType).ConfigureAwait(false);
                if (obj == null)
                    return Response<ResultDTO>.ErrorResponse(
                        $"Result not found by id={id} and navigationType={navigationType}");

                NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO(obj);
                return Response<ResultDTO>.SuccessResponse(nmiDTO as ResultDTO);
            }
            catch (Exception ex)
            {
                return ResponseFromException<ResultDTO>(ex, "Error fetching result");
            }
        }

        /// <summary>
        /// Retrieves all navigation menu items using session context.
        /// Session context provides level scopes and authentication without requiring cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>All navigation menu items</returns>
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenu(
            SessionContextDTO sessionContext, CancellationToken ct = default) =>
            await GetNavigationMenuItems(sessionContext,
                new[] { NavigationType.Folder, NavigationType.Query, NavigationType.QueryExecution, NavigationType.Result },
                loadStatic: true, loadDynamic: true, startsWith: "", ct);

        /// <summary>
        /// Retrieves static navigation menu items using session context.
        /// Session context provides level scopes and authentication without requiring cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <param name="startsWith">Filter for item names</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Static navigation menu items</returns>
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuStaticItems(
            SessionContextDTO sessionContext, string startsWith = "", CancellationToken ct = default) =>
            await GetNavigationMenuItems(sessionContext,
                new[] { NavigationType.Query, NavigationType.Result, NavigationType.Folder },
                loadStatic: true, loadDynamic: false, startsWith, ct);

        /// <summary>
        /// Retrieves dynamic navigation menu items using session context.
        /// Session context provides level scopes and authentication without requiring cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <param name="startsWith">Filter for item names</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Dynamic navigation menu items</returns>
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuDynamicItems(
            SessionContextDTO sessionContext, string startsWith = "", CancellationToken ct = default) =>
            await GetNavigationMenuItems(sessionContext,
                new[] { NavigationType.QueryExecution },
                loadStatic: false, loadDynamic: true, startsWith, ct);

        /// <summary>
        /// Retrieves filtered navigation menu items using session context.
        /// Session context provides level scopes and authentication without requiring cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <param name="includeTypes">Types to include in results</param>
        /// <param name="loadStatic">Whether to load static items</param>
        /// <param name="loadDynamic">Whether to load dynamic items</param>
        /// <param name="startsWith">Filter for item names</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Filtered navigation menu items</returns>
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuItems(
            SessionContextDTO sessionContext, IEnumerable<NavigationType> includeTypes,
            bool loadStatic, bool loadDynamic, string startsWith = "", CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetNavigationMenuItems() START: token={sessionContext.SessionToken}, " +
                        $"includeTypes={string.Join(",", includeTypes)}, startsWith={startsWith}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<IEnumerable<NavigationTreeItemDTO>>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                // Use level scopes from session context instead of cached session
                var getItemsResult = await _objectsRepository.GetICObjects(
                    sessionContext.SessionToken, sessionContext.LevelScopes,
                    loadStatic, loadDynamic, true, false, null, includeTypes, startsWith).ConfigureAwait(false);

                // Remember max changed time as threshold for subsequent calls for dynamic data by GetNavigationMenuDynamicChanges
                if (loadDynamic)
                    _pollTaskService.SetLastDynamicChangeTimeAndLevelScopesForTrackedSession(sessionContext, getItemsResult.MaxChangeDate);

                List<NavigationTreeItemDTO> navigationMenuList = _navigationMenuHelper.BuildNavItemDTOs(
                    new List<NavigationTreeItemDTO>(), getItemsResult.Objects);

                // Register WAITING/EXECUTING executions for high-frequency adaptive polling.
                // Executions loaded here were not submitted through the current app instance,
                // so they are absent from _activeQueries. Without this, HasActiveExecutionsForSession
                // returns false and the background poll uses the slow 2000ms rate, causing
                // WAITING→EXECUTING→FINISHED transitions to be missed entirely.
                if (loadDynamic)
                {
                    foreach (var item in navigationMenuList)
                    {
                        if (item.NavigationType == NavigationType.QueryExecution &&
                            (item.ExecState == QueryStateType.WAITING || item.ExecState == QueryStateType.EXECUTING))
                        {
                            _pollTaskService.TrackExecutionState(item.Id, sessionContext, item.ExecState.Value);
                        }
                    }
                }

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    string navItems = string.Join(", ", navigationMenuList.
                        Select(o => o.Id.ToString() + ": " + o.Name));
                    _logger.LogDebug($"GetNavigationMenuItems() END token={sessionContext.SessionToken}: {navItems}");
                }

                return Response<IEnumerable<NavigationTreeItemDTO>>.SuccessResponse(navigationMenuList);
            }
            catch (Exception ex)
            {
                return ResponseFromException<IEnumerable<NavigationTreeItemDTO>>(ex, "Error fetching navigation menu items");
            }
        }

        /// <summary>
        /// Retrieves dynamic navigation menu changes using session context.
        /// Since session data is no longer cached, change tracking must be handled by the consumer.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <param name="includeTypes">Types to include in results</param>
        /// <param name="startsWith">Filter for item names</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Dynamic navigation menu changes</returns>
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetNavigationMenuDynamicChanges(
            SessionContextDTO sessionContext, IEnumerable<NavigationType> includeTypes,
            string startsWith = "", CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetNavigationMenuDynamicChanges() START: token={sessionContext.SessionToken}, " +
                        $"includeTypes={string.Join(",", includeTypes)}, startsWith={startsWith}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<IEnumerable<NavigationTreeItemDTO>>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                // Note: Since we no longer cache LastDynamicChangeTime, the consumer must track this
                // For now, we'll get all dynamic data without a time filter
                var getItemsResult = await _objectsRepository.GetICObjects(sessionContext.SessionToken, sessionContext.LevelScopes,
                    loadStatic: false, loadDynamic: true, true, false, null, includeTypes, startsWith).ConfigureAwait(false);

                _pollTaskService.SetLastDynamicChangeTimeAndLevelScopesForTrackedSession(sessionContext, getItemsResult.MaxChangeDate);

                List<NavigationTreeItemDTO> navigationMenuList = _navigationMenuHelper.BuildNavItemDTOs(
                    new List<NavigationTreeItemDTO>(), getItemsResult.Objects);

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    string navItems = string.Join(", ", navigationMenuList.
                        Select(o => o.Id.ToString() + ": " + o.Name));
                    _logger.LogDebug($"GetNavigationMenuDynamicChanges() END token={sessionContext.SessionToken}: {navItems}");
                }

                return Response<IEnumerable<NavigationTreeItemDTO>>.SuccessResponse(navigationMenuList);
            }
            catch (Exception ex)
            {
                return ResponseFromException<IEnumerable<NavigationTreeItemDTO>>(ex,"Error fetching navigation menu changes");
            }
        }

        
        public async Task<Response<object>> SetExecAttributesAsync(SessionContextDTO sessionContext,
            int execId, Dictionary<ExecAttType, string>? attributes, CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"SetExecAttributesAsync() START: token={sessionContext.SessionToken}, " +
                        $"execId={execId}, attributes={attributes?.ToString() ?? "null"}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<object>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                // Use level scopes from session context instead of cached session
                await _objectsRepository.SetExecAttributesAsync(sessionContext.SessionToken,
                    execId, sessionContext.UserId, attributes).ConfigureAwait(false);

                return Response<object>.SuccessResponse("Execution attributes set successfully.");
            }
            catch (Exception ex)
            {
                return ResponseFromException<object>(ex, "Error setting execution attributes");
            }
        }

        #endregion
        #region Query methods

        /// <summary>
        /// Executes a query using session context for authentication and user information.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and user information</param>
        /// <param name="queryId">Query ID to execute</param>
        /// <param name="queryParams">Query parameters</param>
        /// <param name="sortColumnsAscending">Sort column preferences</param>
        /// <param name="maxRecords">Max number of result records. If null use default limit of ICS server (1.000.000)</param>
        /// <param name="notifyWhenFinished">Whether to send email notification when finished</param>
        /// <param name="mailNotifyThreshold">Email notification threshold in milliseconds</param>
        /// <param name="mailRecipient">Email recipient</param>
        /// <param name="mailParameters">Additional mail parameters</param>
        /// <param name="resultNameMatch">Result name pattern</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Query execution information</returns>
        public async Task<Response<QueryExecutionDTO>> ExecuteQuery(SessionContextDTO sessionContext, int queryId,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending,
            bool notifyWhenFinished, int? maxRecords = null, int mailNotifyThreshold = 0, string? mailRecipient = null,
            Dictionary<string, string>? mailParameters = null, string? resultNameMatch = null, CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"ExecuteQuery() START: token={sessionContext.SessionToken}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryExecutionDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                QueryNotificationParameters? notificationParams = notifyWhenFinished ?
                    new QueryNotificationParameters
                    {
                        NotifyWhenFinished = notifyWhenFinished,
                        MailRecipient = mailRecipient,
                        MailParameters = mailParameters,
                        MailNotifyThreshold = mailNotifyThreshold
                    } : null;

                // Serialize QueryNotificationParameters to JSON for dataContainer
                string? dataContainer = null;
                if (notificationParams != null)
                {
                    dataContainer = System.Text.Json.JsonSerializer.Serialize(notificationParams);
                    _logger.LogDebug($"Serialized notification parameters to dataContainer: {dataContainer?.Length ?? 0} characters");
                }

                // VALIDATE dataContainer before sending to ICS
                var validationResult = ValidateDataContainer(dataContainer);
                if (!validationResult)
                {
                    _logger.LogError($"ExecuteQuery failed dataContainer validation");
                    return Response<QueryExecutionDTO>.ErrorResponse("ExecuteQuery failed dataContainer validation");
                }

                var execId = await _objectsRepository.ExecuteQueryAsync(sessionContext.SessionToken, queryId, queryParams,
                    sortColumnsAscending, notificationParams, resultNameMatch, maxRecords, dataContainer);
                _pollTaskService.AddQueryExecution(execId, sessionContext, QueryStateType.NOT_INITIALIZED,
                    notificationParams);

                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"ExecuteQuery() started for queryID={queryId} with queryExecID={execId}");

                var queryExec = await _objectsRepository.GetExecutionAsync(sessionContext.SessionToken, execId);

                return queryExec != null
                    ? Response<QueryExecutionDTO>.SuccessResponse(_navigationMenuHelper.BuildExecutionDTO(queryExec))
                    : Response<QueryExecutionDTO>.ErrorResponse($"Failed to get details of execution by execId {execId}");
            }
            catch (Exception ex)
            {
                return ResponseFromException<QueryExecutionDTO>(ex, "Error on query execution");
            }
        }

        /// <summary>
        /// Retrieves the state of a query execution using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="execId">The execution ID</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Query execution state information</returns>
        public async Task<Response<QueryExecutionDTO>> GetExecutionAsync(SessionContextDTO sessionContext, int execId, CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetExecutionAsync() START: token={sessionContext.SessionToken}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryExecutionDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var queryExec = await _objectsRepository.GetExecutionAsync(sessionContext.SessionToken, execId);

                if (queryExec != null)
                {
                    // Return the state by SuccessResponse even if the execution state failed.
                    // The actual query execution error is transferred with the QueryExecutionDTO
                    return Response<QueryExecutionDTO>.SuccessResponse(_navigationMenuHelper.BuildExecutionDTO(queryExec));
                }
                else
                    return Response<QueryExecutionDTO>.ErrorResponse(
                            $"General error on query execution state for query execution id {execId}");
            }
            catch (Exception ex)
            {
                return ResponseFromException<QueryExecutionDTO>(ex, "Error fetching query execution state");
            }
        }

        /// <summary>
        /// Retrieves query executions using session context for user filtering.
        /// Session context provides user information without requiring cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and user information</param>
        /// <param name="stateFilter">Execution state filter</param>
        /// <param name="createdAfter">Creation time filter</param>
        /// <param name="changedAfter">Change time filter</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Filtered query executions</returns>
        public async Task<Response<IEnumerable<QueryExecutionDTO>>> GetExecutionsAsync(
            SessionContextDTO sessionContext, IEnumerable<QueryStateType>? stateFilter = null,
            DateTime? createdAfter = null, DateTime? changedAfter = null,
            CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetExecutionsAsync() START: token={sessionContext.SessionToken}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<IEnumerable<QueryExecutionDTO>>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                // Use user information from session context instead of cached session
                var queryExecs = await _objectsRepository.GetExecutionsAsync(sessionContext.SessionToken,
                    sessionContext.UserId, sessionContext.TenantCode, sessionContext.Login, stateFilter, createdAfter, changedAfter);

                if (queryExecs != null)
                    return Response<IEnumerable<QueryExecutionDTO>>.SuccessResponse(
                        _navigationMenuHelper.BuildExecutionDTOs(queryExecs));
                else
                    return Response<IEnumerable<QueryExecutionDTO>>.ErrorResponse($"Query executions not found.");
            }
            catch (Exception ex)
            {
                return ResponseFromException<IEnumerable<QueryExecutionDTO>>(ex,
                    "Error fetching query execution state");
            }
        }

        /// <summary>
        /// Creates a lookup object using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="queryId">Query ID for the lookup</param>
        /// <param name="lookupEntityId">Lookup entity ID</param>
        /// <param name="lookupEntityFieldId">Lookup entity field ID</param>
        /// <param name="maxRecords">Maximum records to return</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Lookup information</returns>
        public async Task<Response<LookupDTO>> CreateLookup(SessionContextDTO sessionContext, int queryId, int lookupEntityId,
            int lookupEntityFieldId, int maxRecords, CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"CreateLookup() START: token={sessionContext.SessionToken}, lookupEntityId={lookupEntityId}, " +
                        $"lookupEntityFieldId={lookupEntityFieldId}, maxRecords={maxRecords}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<LookupDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var query = await GetCachedCurrentQuery(sessionContext.SessionToken, queryId);
                if (_currentLookupQuery == null)
                    return Response<LookupDTO>.ErrorResponse(ErrCodes.GeneralError,
                        $"Failed to get query by id: {queryId}");

                var lookup = await _objectsRepository.CreateLookup(sessionContext.SessionToken, query, lookupEntityId,
                    lookupEntityFieldId, maxRecords);

                if (lookup != null)
                    return Response<LookupDTO>.SuccessResponse(
                        _navigationMenuHelper.BuildLookupDTO(lookup));
                else
                    return Response<LookupDTO>.ErrorResponse($"CreateLookup failed.");
            }
            catch (Exception ex)
            {
                return ResponseFromException<LookupDTO>(ex,
                    "Error creating lookup");
            }
        }

        /// <summary>
        /// Retrieves lookup list data using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="queryId">Query ID for the lookup</param>
        /// <param name="lookupId">Lookup object ID</param>
        /// <param name="recordIndex">Starting record index</param>
        /// <param name="maxRecords">Maximum records to return</param>
        /// <param name="filters">Optional filter criteria</param>
        /// <param name="ct">Cancellation token</param>
        /// <returns>Lookup list data</returns>
        public async Task<Response<LookupListDTO>> GetLookupList(SessionContextDTO sessionContext, int queryId, long lookupId,
            int recordIndex, int maxRecords, Dictionary<string, string>? filters, CancellationToken ct = default)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetLookupList() START: token={sessionContext.SessionToken}, lookupId={lookupId}, " +
                        $"recordIndex={recordIndex}, filters={filters}");

                // Validate session first instead of retrieving from cache
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<LookupListDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var query = await GetCachedCurrentQuery(sessionContext.SessionToken, queryId);
                if (query == null)
                    return Response<LookupListDTO>.ErrorResponse(ErrCodes.GeneralError,
                        $"Failed to get query by id: {queryId}");

                var lookup = await _objectsRepository.GetLookupList(sessionContext.SessionToken, query, lookupId,
                    recordIndex, maxRecords, filters);

                if (lookup != null && lookup.LookupList != null)
                {
                    LookupListDTO lookupDTO = new LookupListDTO
                    {
                        Items = lookup.LookupList,
                        RecordCount = lookup.RecordCount.Value,
                        TotalRecordCount = lookup.TotalRecordCount.Value
                    };
                    return Response<LookupListDTO>.SuccessResponse(lookupDTO);
                }
                else
                {
                    return Response<LookupListDTO>.ErrorResponse($"GetLookupList failed.");
                }
            }
            catch (Exception ex)
            {
                return ResponseFromException<LookupListDTO>(ex,
                    "Error getting lookup list");
            }
        }

        /// <summary>
        /// Retrieves cached current query for lookup operations.
        /// Note: This method still uses local caching for the current lookup query only.
        /// </summary>
        /// <param name="sessionToken">Session token for authentication</param>
        /// <param name="queryId">Query ID to retrieve</param>
        /// <returns>Cached or newly loaded query object</returns>
        private async Task<ICQuery?> GetCachedCurrentQuery(string sessionToken, int queryId)
        {
            if (_currentLookupQuery == null || _currentLookupQuery?.Id != queryId)
            {
                _currentLookupQuery?.Dispose(); // Release lookups of previously loaded query
                _currentLookupQuery = await _objectsRepository.GetQueryDetails(sessionToken, queryId);
            }
            return _currentLookupQuery;
        }

        /// <summary>
        /// Cleanup method for session-related resources.
        /// Since sessions are no longer cached, this primarily handles query cleanup.
        /// </summary>
        /// <param name="sessionToken">Session token for identification</param>
        private async Task CleanupSessionAsync(string sessionToken)
        {
            //Dispose last loaded query and its resources (lookups)
            _currentLookupQuery?.Dispose();

            //Remove the tracked sessions from the polling list
            _pollTaskService.RemoveTrackedSessions(new List<string> { sessionToken });

            _currentLookupQuery = null;
        }

        #endregion

        #region Meta Data Methods

        /// <summary>
        /// Retrieves entity groups using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <returns>Grouped entity data</returns>
        
        /// <summary>
        /// Retrieves entity relationships using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="entityId">The entity ID</param>
        /// <returns>Entity relationships</returns>
        
        /// <summary>
        /// Retrieves entity attributes using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="entityId">The entity ID</param>
        /// <returns>Entity attributes</returns>
        #endregion

        #region Execution Management Methods

        /// <summary>
        /// Removes execution using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <param name="execId">Execution ID to remove</param>
        /// <param name="removeMode">Remove mode (Archive or Delete)</param>
        /// <returns>Updated execution item or null if deleted</returns>
        public async Task<Response<QueryExecutionDTO?>> RemoveExecutionAsync(SessionContextDTO sessionContext, int execId, RemoveType removeMode)
        {
            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryExecutionDTO?>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                NavigationTreeItemDTO? executionDTO = null;

                // Call ICS directly through repository
                await _objectsRepository.RemoveExecutionAsync(sessionContext.SessionToken, execId, removeMode);

                // For archive mode, get the execution back to return it
                if (removeMode == RemoveType.Archive)
                {
                    // Get execution from archive set using session context level scopes
                    return await GetExecutionAsync(sessionContext, execId);
                }

                return Response<QueryExecutionDTO?>.SuccessResponse(null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing execution {ExecId} with mode {RemoveMode}", execId, removeMode);
                return ResponseFromException<QueryExecutionDTO?>(ex, $"Error removing execution: {ex.Message}");
            }
        }

        /// <summary>
        /// Restores execution from archive using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="execId">Execution ID to restore</param>
        /// <returns>Restored execution item</returns>
        public async Task<Response<QueryExecutionDTO>> RestoreExecutionAsync(SessionContextDTO sessionContext, int execId, string? restoreName = null)
        {
            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryExecutionDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                // Call ICS to restore execution
                await _objectsRepository.RestoreExecutionAsync(sessionContext.SessionToken, execId, restoreName);

                // Get the restored execution from workset
                var execution = await _objectsRepository.GetExecutionAsync(sessionContext.SessionToken, execId);
                if (execution != null)
                {
                    var executionDTO = _navigationMenuHelper.BuildExecutionDTO(execution);
                    return Response<QueryExecutionDTO>.SuccessResponse(executionDTO);
                }

                return Response<QueryExecutionDTO>.ErrorResponse($"Execution {execId} not found after restore");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error restoring execution {ExecId}", execId);
                return ResponseFromException<QueryExecutionDTO>(ex, "Error restoring execution");
            }
        }

        /// <summary>
        /// Renames execution using session context for authentication.
        /// Session validation is performed instead of relying on cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication information</param>
        /// <param name="execId">Execution ID to rename</param>
        /// <param name="newName">New name for the execution</param>
        /// <returns>Updated execution item</returns>
        public async Task<Response<QueryExecutionDTO>> RenameExecutionAsync(SessionContextDTO sessionContext, int execId, string newName)
        {
            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<QueryExecutionDTO>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                if (string.IsNullOrWhiteSpace(newName))
                    return Response<QueryExecutionDTO>.ErrorResponse("Invalid new name provided.");

                // Call ICS to rename execution
                var renameResult = await _objectsRepository.RenameExecutionAsync(sessionContext.SessionToken, execId, newName);

                // Get the updated execution
                var execution = await _objectsRepository.GetExecutionAsync(sessionContext.SessionToken, execId);
                if (execution != null)
                {
                    var executionDTO = _navigationMenuHelper.BuildExecutionDTO(execution);
                    return Response<QueryExecutionDTO>.SuccessResponse(executionDTO);
                }

                return Response<QueryExecutionDTO>.ErrorResponse($"Execution {execId} not found after rename");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error renaming execution {ExecId} to '{NewName}'", execId, newName);
                return ResponseFromException<QueryExecutionDTO> (ex, "Error renaming execution");
            }
        }

        /// <summary>
        /// Gets all archived items using session context for authentication and level scopes.
        /// Session context provides level scopes without requiring cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <returns>List of archived items</returns>
        public async Task<Response<IEnumerable<NavigationTreeItemDTO>>> GetArchivedItemsAsync(SessionContextDTO sessionContext)
        {
            try
            {
                // Validate session first
                var sessionValidation = await _userRepo.ValidateSessionAsync(sessionContext.SessionToken);
                if (!sessionValidation.IsValid)
                    return Response<IEnumerable<NavigationTreeItemDTO>>.ErrorResponse(ErrCodes.SessionTokenError,
                        $"Invalid session token provided: {sessionContext.SessionToken}");

                var archivedExecutions = await GetArchivedExecutionsFromICS(sessionContext);
                archivedExecutions.ForEach(x => x.IsArchived = true);
                return Response<IEnumerable<NavigationTreeItemDTO>>.SuccessResponse(archivedExecutions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting archived executions for session {SessionToken}", sessionContext.SessionToken);
                return ResponseFromException<IEnumerable<NavigationTreeItemDTO>>(ex, "Error getting archived executions");
            }
        }


        /// <summary>
        /// Helper method to get archived executions from ICS using session context.
        /// Uses level scopes from session context instead of cached session data.
        /// </summary>
        /// <param name="sessionContext">Session context containing authentication and level scopes</param>
        /// <returns>List of archived execution items</returns>
        private async Task<List<NavigationTreeItemDTO>> GetArchivedExecutionsFromICS(SessionContextDTO sessionContext)
        {
            // Get items from ARCHIVESET only using level scopes from session context
            var getItemsResult = await _objectsRepository.GetICObjects(sessionContext.SessionToken, sessionContext.LevelScopes,
                loadStatic: false, loadDynamic: true, loadWorkSet: false, loadArchiveSet: true,
                modifiedAfter: null,
                new[] { NavigationType.QueryExecution },
                startsWith: "");

            return _navigationMenuHelper.BuildNavItemDTOs(new List<NavigationTreeItemDTO>(), getItemsResult.Objects);
        }

        public static Response<T> ResponseFromException<T>(Exception ex, string defaultMessage)
            where T : class 
            => ex switch
        {
            DataProviderException de => Response<T>.ErrorResponse(details: de.Details),
            HttpRequestException httpExc => Response<T>.ErrorResponse(errorMessage: $"{defaultMessage}: {httpExc.Data.ToString()}" ),
            _ => Response<T>.ErrorResponse(errorMessage: $"{defaultMessage}: { ex.Message }")
        };

        #endregion
    }
}