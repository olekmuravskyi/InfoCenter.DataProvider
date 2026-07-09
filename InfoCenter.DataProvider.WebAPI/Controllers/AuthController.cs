using InfoCenter.Common.DTOs;
using InfoCenter.Common.Enums;
using InfoCenter.Common.Models;
using InfoCenter.DataProvider.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace InfoCenter.DataProvider.WebAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private IDataProviderService _dataProviderService;

        public AuthController(IDataProviderService dataProviderService)
        {
            _dataProviderService = dataProviderService;
        }

        // GET: api/<MetaDataController>
        [HttpGet("Login/{login}/{password}/{tenant}")]
        public async Task<Response<SessionDTO>> Login(string login,
            string password, string tenant)
        {
            return await _dataProviderService.GetSession(login, password, tenant,
                new List<LevelScope> { LevelScope.USER, LevelScope.TENANT, LevelScope.INSTANCE });
        }
    }
}
