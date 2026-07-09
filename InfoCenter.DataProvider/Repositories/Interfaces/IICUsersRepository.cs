using InfoCenter.Common.ICSObjects;

namespace InfoCenter.DataProvider.Repositories.Interfaces
{
    /// <summary>
    /// Defines methods for managing user sessions in the InfoCenter system.
    /// </summary>
    public interface IICUsersRepository
    {
        /// <summary>
        /// Retrieves a user session by authenticating with login credentials and tenant.
        /// </summary>
        /// <param name="login">The user's login name.</param>
        /// <param name="pwd">The user's password.</param>
        /// <param name="tenant">The tenant identifier.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the user session.</returns>
        Task<ICUserSession> GetSession(string login, string pwd, string tenant);

        /// <summary>
        /// Retrieves a user session by authenticating with delegated login using external authentication provider.
        /// </summary>
        /// <param name="surrogateUserName">Surrogate username for ICS authentication</param>
        /// <param name="surrogateUserPwd">Surrogate password for ICS authentication</param>
        /// <param name="tenantCode">Tenant code</param>
        /// <param name="aciService">ACI service identifier</param>
        /// <param name="authProviderServiceUrl">URL of the authentication provider service</param>
        /// <param name="authProviderServiceUser">Username for authentication provider service</param>
        /// <param name="authProviderServicePwd">Password for authentication provider service</param>
        /// <param name="claims">Dictionary of claims from OIDC Provider</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the user session.</returns>
        Task<ICUserSession> GetSessionDelegate(
            string surrogateUserName,
            string surrogateUserPwd,
            string tenantCode,
            string aciService,
            string authProviderServiceUrl,
            string authProviderServiceUser,
            string authProviderServicePwd,
            Dictionary<string, string> claims);

        /// <summary>
        /// Validates a user session by token and retrieves instance settings.
        /// </summary>
        /// <param name="token">The session token.</param>
        /// <returns>A task that returns instance settings response with extensions and validation status</returns>
        Task<ICInstanceSettings> ValidateSessionAsync(string token);

        /// <summary>
        /// Logs out the user associated with the specified token.
        /// </summary>
        /// <param name="token">The session token.</param>
        /// <returns>A task that represents the asynchronous logout operation.</returns>
        Task LogoutAsync(string token);
    }
}
