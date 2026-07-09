using InfoCenter.DataProvider.Models.XmlObjects;
using InfoCenter.DataProvider.Repositories.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace InfoCenter.DataProvider.Repositories.Xml
{
    public  class XmlUsersRepository : IICUsersRepository
    {
        private readonly IMemoryCache _cache;
        //private readonly string _xmlPath;
        private static int _sessionCount;

        public XmlUsersRepository(IMemoryCache cache)
        {
            _cache = cache;
            //_xmlPath = xmlPath;
            _sessionCount = 0;
        }

        public async Task<ICUserSession> GetSession(string login, string pwd, string tenant)
        {
            string cacheKeyLogin = $"ICLogin_Cache_{login}_{tenant}";
            var cachedData = _cache.Get<ICUserSession>(cacheKeyLogin);

            if (cachedData != null)
                return cachedData;

            // Create dummy user session object

            ICUserSession userSession = new ICUserSession
            {
                Login = login,
                Tenant = tenant,
                FirstName = "Dummy",
                LastName = "Dummy",
                UserId = 1,
                OwnerId = 2,
                UserRootFolderId = -1,
                SessionId = ++_sessionCount
            };

            //var cacheEntryOptions = new MemoryCacheEntryOptions()
            //    .SetAbsoluteExpiration(TimeSpan.FromMinutes(10));

            _cache.Set(cacheKeyLogin, userSession);
            
            string cacheKeySession = $"ICSessions_Cache_{userSession.SessionId}";
            _cache.Set(cacheKeySession, userSession);

            return userSession;
        }

        public async Task<ICUserSession?> GetSession(string token)
        {
            string cacheKey = $"ICSessions_Cache_{token}";
            var cachedSession = _cache.Get<ICUserSession>(cacheKey);
            return cachedSession;
        }
    }
}
