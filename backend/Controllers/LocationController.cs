using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]

public class LocationController : ControllerBase
{
    private readonly ILocationService _locationService;

    public LocationController(ILocationService locationService)
    {
        _locationService = locationService;
    }

    [HttpPost("countries")]
    public async Task<IActionResult> GetAllCountriesAsync()
    {
        var countries = await _locationService.GetAllCountriesAsync();
        return Ok(countries);
    }
    
    [HttpGet("{countryId}/1stUnit")]
    public async Task<IActionResult> Get1stLocations(int countryId)
    {
        var Locations = await _locationService.Get1stLocations(countryId);
        return Ok(Locations);
    }
    
     [HttpGet("{countryId}/{firstUnitId}/2ndUnit")]
    public async Task<IActionResult> Get2ndLocations(int countryId,int firstUnitId)
    {
        var Locations = await _locationService.Get2ndLocations(countryId,firstUnitId);
        return Ok(Locations);
    }

}