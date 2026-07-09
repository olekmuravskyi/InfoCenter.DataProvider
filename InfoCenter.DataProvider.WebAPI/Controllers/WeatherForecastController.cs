using InfoCenter.DataProvider.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace InfoCenter.DataProvider.WebAPI.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class WeatherForecastController : ControllerBase
    {
        private static readonly string[] Summaries = new[]
        {
            "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
        };

        private readonly ILogger<WeatherForecastController> _logger;
        private readonly IDataProviderService _dataProviderService;


        public WeatherForecastController(ILogger<WeatherForecastController> logger, IDataProviderService dataProviderService)
        {
            _logger = logger;
            _dataProviderService = dataProviderService; 
        }

        //[HttpGet(Name = "GetWeatherForecast")]
        //public IEnumerable<WeatherForecast> Get()
        //{
        //    //return Enumerable.Range(1, 5).Select(index => new WeatherForecast
        //    //{
        //    //    Date = DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
        //    //    TemperatureC = Random.Shared.Next(-20, 55),
        //    //    Summary = Summaries[Random.Shared.Next(Summaries.Length)]
        //    //})
        //    //.ToArray();

        //    var result = _dataProviderService.GetNavigationMenu();

        //    return null;
        //}
    }
}
