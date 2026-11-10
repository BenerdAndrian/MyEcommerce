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

    // Đọc dữ liệu nhưng lịch sử là POST (frontend đang dùng) → thêm GET, giữ POST để không vỡ client
    [HttpGet("countries")]
    [HttpPost("countries")]
    [ProducesResponseType<List<CountryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllCountriesAsync()
    {
        var countries = await _locationService.GetAllCountriesAsync();
        return Ok(countries);
    }
    
    [HttpGet("{countryId}/1stUnit")]
    [ProducesResponseType<List<FirstUnitLocationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get1stLocations(int countryId)
    {
        var Locations = await _locationService.Get1stLocations(countryId);
        return Ok(Locations);
    }
    
     [HttpGet("{countryId}/{firstUnitId}/2ndUnit")]
     [ProducesResponseType<List<SecondUnitLocationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get2ndLocations(int countryId,int firstUnitId)
    {
        var Locations = await _locationService.Get2ndLocations(countryId,firstUnitId);
        return Ok(Locations);
    }

}