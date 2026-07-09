using InfoCenter.DataProvider.Enums;
using InfoCenter.DataProvider.Models.Commons;
using InfoCenter.DataProvider.Models.DTOs;
using InfoCenter.DataProvider.Models.XmlObjects;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Services.Interfaces;
using InfoCenter.DataProvider.Services.Rest;
using InfoCenter.DataProvider.Utilities;
using Microsoft.Extensions.Logging;


namespace InfoCenter.DataProvider.Services.Xml
{
    public class XmlDataProviderService : IDataProviderService
    {
        private readonly IICUsersRepository _usersRepository;
        private readonly IICObjectsRepository _objectsRepository;
        private readonly IICMetadataRepository _mdRepo;
        private readonly ILogger<RestDataProviderService> _logger;
        private readonly MetaDataHelper _metaDataHelper = MetaDataHelper.GetInstance();
        private readonly NavigationMenuHelper _navigationMenuHelper;

        public XmlDataProviderService(IICObjectsRepository objectsRepository,
            IICMetadataRepository metadataRepository, IICUsersRepository usersRepository,
            ILogger<RestDataProviderService> logger)
        {
            _objectsRepository = objectsRepository;
            _mdRepo = metadataRepository;
            _usersRepository = usersRepository;
            _logger = logger;
            _navigationMenuHelper = new NavigationMenuHelper(_logger);
        }

        #region Session management methods

        public async Task<Response<SessionDTO>> GetSession(string login, string pwd, string tenant)
        {
            if (login.Length <= 0)
            {
                return Response<SessionDTO>.ErrorResponse("Invalid login provided.");
            }
            try
            {
                var obj = await _usersRepository.GetSession(login, pwd, tenant);
                var sessionDTO = UserHelper.GetInstance().ProcessUserSession(obj);
                return Response<SessionDTO>.SuccessResponse(sessionDTO);
            }
            catch (Exception ex)
            {
                // Log the exception
                return Response<SessionDTO>.ErrorResponse(
                    $"Login error: {ex.Message}");
            }
        }

        public async Task<Response<SessionDTO>> GetSession(string token)
        {
            if (token.Length <= 0)
            {
                return Response<SessionDTO>.ErrorResponse("Invalid session token provided.");
            }
            try
            {
                var obj = await _usersRepository.GetSession(token);
                var sessionDTO = UserHelper.GetInstance().ProcessUserSession(obj);
                return Response<SessionDTO>.SuccessResponse(sessionDTO);
            }
            catch (HttpRequestException httpExc)
            {
                // Log the exception
                return Response<SessionDTO>.ErrorResponse(
                    $"Login error: {httpExc.Data.ToString()}");
            }
            catch (Exception ex)
            {
                // Log the exception
                return Response<SessionDTO>.ErrorResponse(
                    $"Login error: {ex.Message}");
            }
        }

        #endregion


        #region Navigation Menu methods

        /// <summary>
        /// Retrieves the navigation menu.
        /// </summary>
        /// <returns>A task that represents the asynchronous operation. The task result contains a generic response with the navigation menu.</returns>
        public async Task<Response<NavigationMenuItemDTO>> GetNavigationMenuItem(string token, 
            int id, NavigationType navigationType)
        {
            if (id <= 0)
            {
                return Response<NavigationMenuItemDTO>.ErrorResponse("Invalid ID provided.");
            }

            try
            {
                //Get session object with root folder id
                var userSession = await _usersRepository.GetSession(token);
                if (userSession == null)
                    return Response<NavigationMenuItemDTO>.ErrorResponse(
                        $"Invalid session token provided: {token}");

                var obj = await _objectsRepository.GetICObjectDetails(token, userSession.UserRootFolderId,
                    id, navigationType).ConfigureAwait(false);
                if (obj == null)
                    return Response<NavigationMenuItemDTO>.ErrorResponse(
                        $"Item not found by navigationType={navigationType} and id={id}");

                //NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO( new NavigationMenuItemDTO(), obj);
                NavigationMenuItemDTO nmiDTO = _navigationMenuHelper.BuildNavItemDTO(obj);
                return Response<NavigationMenuItemDTO>.SuccessResponse(nmiDTO);
            }
            catch (Exception ex)
            {
                // Log the exception
                return Response<NavigationMenuItemDTO>.ErrorResponse(
                    $"Error fetching navigation menu item: {ex.Message}");
            }
        }

        /// <summary>
        /// Retrieves a specific navigation menu item.
        /// </summary>
        /// <param name="id">The ID of the navigation item.</param>
        /// <param name="navigationType">The type of navigation.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains a generic response with the navigation menu item.</returns>
        public async Task<Response<IEnumerable<NavigationMenuDTO>>> GetNavigationMenu(string token)
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetNavigationMenu() START: token={token}");

                //Get session object with root folder id
                var userSession = await _usersRepository.GetSession(token);
                if (userSession == null)
                    return Response<IEnumerable<NavigationMenuDTO>>.ErrorResponse(
                        $"Invalid session token provided: {token}");

                var objectList = await _objectsRepository.GetICObjects(
                    token, userSession.UserRootFolderId).ConfigureAwait(false);
                List<NavigationMenuDTO> navigationMenuList = _navigationMenuHelper.BuildNavItemDTOs(
                    new List<NavigationMenuDTO>(), objectList);

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    string navObjects = string.Join(", ", navigationMenuList.
                        Select(o => o.Id.ToString() + ": " + o.Name));
                    _logger.LogDebug($"GetNavigationMenu() END token={token}: {navObjects}");
                }
                return Response<IEnumerable<NavigationMenuDTO>>.SuccessResponse(navigationMenuList);
            }
            catch (Exception ex)
            {
                // Log the exception (consider using a logging framework)
                return Response<IEnumerable<NavigationMenuDTO>>.ErrorResponse(
                    $"Error fetching navigation menu: {ex.Message}");
            }
        }

        public async Task<Response<IEnumerable<NavigationMenuDTO>>> GetNavigationMenuItems(string token,
            bool recursive, IEnumerable<NavigationType> includeTypes, string startsWith = "")
        {
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                    _logger.LogDebug($"GetNavigationMenuItems() START: token={token}, " +
                        $"includeTypes={includeTypes.ToArray()}, startsWith={startsWith}");

                //Get session object with root folder id
                var userSession = await _usersRepository.GetSession(token);
                if (userSession == null)
                    return Response<IEnumerable<NavigationMenuDTO>>.ErrorResponse(
                        $"Invalid session token provided: {token}");

                var objectList = await _objectsRepository.GetICObjects(
                    token, userSession.UserRootFolderId, recursive, includeTypes, startsWith).ConfigureAwait(false);

                List<NavigationMenuDTO> navigationMenuList = _navigationMenuHelper.BuildNavItemDTOs(
                    new List<NavigationMenuDTO>(), objectList);

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    string navItems = string.Join(", ", navigationMenuList.
                        Select(o => o.Id.ToString() + ": " + o.Name));
                    _logger.LogDebug($"GetNavigationMenuItems() END token={token}: {navItems}");
                }
                return Response<IEnumerable<NavigationMenuDTO>>.SuccessResponse(navigationMenuList);
            }
            catch (Exception ex)
            {
                // Log the exception (consider using a logging framework)
                return Response<IEnumerable<NavigationMenuDTO>>.ErrorResponse(
                    $"Error fetching navigation menu: {ex.Message}");
            }
        }

        public async Task<Response<QueryExecutionDTO>> ExecuteQuery(string token, int queryId,
            Dictionary<int, string> queryParams, Dictionary<string, bool> sortColumnsAscending)
        {
            throw new NotImplementedException();
        }


        public async Task<Response<QueryExecutionDTO>> GetQueryExecState(string token, int queryExecId)
        {
            throw new NotImplementedException();
        }

        #endregion
    }
}
