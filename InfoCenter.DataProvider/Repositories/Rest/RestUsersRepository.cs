using InfoCenter.Common.Enums;
using InfoCenter.Common.ICSObjects;
using InfoCenter.DataProvider.Repositories.Interfaces;
using InfoCenter.DataProvider.Utilities;
using InfoCenter.Auth.Services; // Add this
using Microsoft.Extensions.Logging; // Add this for better error handling

namespace InfoCenter.DataProvider.Repositories.Rest
{
    /// <summary>
    /// Repository for managing user sessions using REST APIs.
    /// Uses InfoCenter.Auth package's IICSRestService for authentication operations.
    /// </summary>
    internal class RestUsersRepository : IICUsersRepository
    {
        private readonly IICSRestService _icsRestService;
        private readonly ILogger<RestUsersRepository> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="RestUsersRepository"/> class.
        /// </summary>
        /// <param name="icsRestService">The ICS REST service for authentication operations.</param>
        /// <param name="logger">Logger instance for error handling.</param>
        public RestUsersRepository(
            IICSRestService icsRestService,
            ILogger<RestUsersRepository> logger)
        {
            _icsRestService = icsRestService ?? throw new ArgumentNullException(nameof(icsRestService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Authenticates a user and returns a session object.
        /// </summary>
        public async Task<ICUserSession> GetSession(string login, string pwd, string tenantCode)
        {
            if (string.IsNullOrWhiteSpace(login)) 
                throw new ArgumentException("Login cannot be null or empty.", nameof(login));
            if (string.IsNullOrWhiteSpace(pwd)) 
                throw new ArgumentException("Password cannot be null or empty.", nameof(pwd));
            if (string.IsNullOrWhiteSpace(tenantCode)) 
                throw new ArgumentException("Tenant code cannot be null or empty.", nameof(tenantCode));

            try
            {
                ICUserSession userSession = await _icsRestService.LoginAsync(login, pwd, tenantCode);
                return userSession;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Login failed for user {Login} in tenant {Tenant}", login, tenantCode);
                throw new DataProviderException(
                    $"Login failed for user '{login}': {ex.Message}",
                    ErrCodes.GeneralError,
                    nameof(GetSession));
            }
        }

        /// <summary>
        /// Authenticates a user using delegated login with external authentication provider.
        /// </summary>
        public async Task<ICUserSession> GetSessionDelegate(
            string surrogateUserName,
            string surrogateUserPwd,
            string tenantCode,
            string aciService,
            string authProviderServiceUrl,
            string authProviderServiceUser,
            string authProviderServicePwd,
            Dictionary<string, string> claims)
        {
            if (string.IsNullOrWhiteSpace(surrogateUserName))
                throw new ArgumentException("Surrogate username cannot be null or empty.", nameof(surrogateUserName));
            if (string.IsNullOrWhiteSpace(surrogateUserPwd))
                throw new ArgumentException("Surrogate password cannot be null or empty.", nameof(surrogateUserPwd));
            if (string.IsNullOrWhiteSpace(tenantCode))
                throw new ArgumentException("Tenant code cannot be null or empty.", nameof(tenantCode));
            if (string.IsNullOrWhiteSpace(aciService))
                throw new ArgumentException("ACI service cannot be null or empty.", nameof(aciService));
            if (string.IsNullOrWhiteSpace(authProviderServiceUrl))
                throw new ArgumentException("Auth provider service URL cannot be null or empty.", nameof(authProviderServiceUrl));
            if (claims == null || claims.Count == 0)
                throw new ArgumentException("Claims cannot be null or empty.", nameof(claims));

            try
            {
                ICUserSession userSession = await _icsRestService.LoginDelegateAsync(
                    surrogateUserName,
                    surrogateUserPwd,
                    tenantCode,
                    aciService,
                    authProviderServiceUrl,
                    authProviderServiceUser,
                    authProviderServicePwd,
                    claims);
                return userSession;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Delegated login failed for surrogate user {SurrogateUser}", surrogateUserName);
                throw new DataProviderException(
                    $"Delegated login failed for surrogate user '{surrogateUserName}': {ex.Message}",
                    ErrCodes.GeneralError,
                    nameof(GetSessionDelegate));
            }
        }

        /// <summary>
        /// Validates a user session by token and retrieves instance settings.
        /// </summary>
        public async Task<ICInstanceSettings> ValidateSessionAsync(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                throw new ArgumentException("Token cannot be null or empty.", nameof(token));

            try
            {
                return await _icsRestService.ValidateSessionAsync(token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Session validation failed for token");
                throw new DataProviderException(
                    $"Session validation failed: {ex.Message}",
                    ErrCodes.SessionTokenError,
                    nameof(ValidateSessionAsync));
            }
        }

        /// <summary>
        /// Logs out a user session.
        /// </summary>
        public async Task LogoutAsync(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return;

            try
            {
                await _icsRestService.LogoutAsync(token);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error during logout");
                throw new DataProviderException(
                    $"HTTP error during logout: {ex.Message}",
                    ErrCodes.LogoutError,
                    nameof(LogoutAsync));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during logout");
                throw new DataProviderException(
                    $"Error during logout: {ex.Message}",
                    ErrCodes.GeneralError,
                    nameof(LogoutAsync));
            }
        }
    }
}