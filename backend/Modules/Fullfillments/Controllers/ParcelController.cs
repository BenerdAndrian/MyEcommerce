//create-read
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/shipments/{shipmentId:int}/parcels")]
[Authorize(Roles = "Admin")]
public class ParcelController : ControllerBase
{
    private readonly IParcelService _parcelService;

    public ParcelController(
        IParcelService parcelService)
    {
        _parcelService = parcelService;
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        int shipmentId,
        [FromBody] CreateParcelDto dto)
    {
        var result =
            await _parcelService.CreateAsync(
                shipmentId,
                dto);

        return CreatedAtAction(
            nameof(GetById),
            new
            {
                shipmentId,
                parcelId = result.ParcelId
            },
            result);
    }

    [HttpGet]
    public async Task<IActionResult> GetByShipmentId(
        int shipmentId)
    {
        var result =
            await _parcelService
                .GetByShipmentIdAsync(shipmentId);

        return Ok(result);
    }

    [HttpGet("{parcelId:int}")]
    public async Task<IActionResult> GetById(
        int shipmentId,
        int parcelId)
    {
        var result =
            await _parcelService
                .GetByIdAsync(shipmentId, parcelId);

        return Ok(result);
    }
}