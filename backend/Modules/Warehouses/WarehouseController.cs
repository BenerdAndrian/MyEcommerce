using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class WarehouseController : ControllerBase
{
    private readonly IWarehouseService _warehouseService;
    private readonly IAddressGeoCodingService _addressGeoCodingService;

    public WarehouseController(
        IWarehouseService warehouseService,
        IAddressGeoCodingService addressGeoCodingService)
    {
        _warehouseService = warehouseService;
        _addressGeoCodingService = addressGeoCodingService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var warehouses =
            await _warehouseService.GetAllAsync();

        return Ok(warehouses);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var warehouse =
            await _warehouseService.GetByIdAsync(id);

        return Ok(warehouse);
    }

    // Geocode địa chỉ warehouse, trả về preview token dùng khi Create/Update
    [HttpPost("preview")]
    public async Task<IActionResult> Preview(
        [FromBody] PreviewAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(
            await _addressGeoCodingService.PreviewAsync(
                dto,
                cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateWarehouseDto dto)
    {
        var warehouse =
            await _warehouseService.CreateAsync(dto);

        return CreatedAtAction(
            nameof(GetById),
            new { id = warehouse.WarehouseID },
            warehouse);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateWarehouseDto dto)
    {
        var warehouse =
            await _warehouseService.UpdateAsync(
                id,
                dto);

        return Ok(warehouse);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _warehouseService.DeleteAsync(id);

        return NoContent();
    }
}
