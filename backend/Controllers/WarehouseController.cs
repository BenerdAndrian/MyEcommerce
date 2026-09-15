using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class WarehouseController : ControllerBase
{
    private readonly IWarehouseService _warehouseService;
    private readonly IAddressGeoCodingService _addressGeoCodingService;
    public WarehouseController(
        IWarehouseService warehouseService)
    {
        _warehouseService = warehouseService;
    }
     [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var warehouses =
            await _warehouseService.GetAllAsync();

        return Ok(warehouses);
    }
    [Authorize(Roles = "Admin")]
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var warehouse =
            await _warehouseService.GetByIdAsync(id);

        return Ok(warehouse);
    }
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(
        CreateWarehouseDto dto)
    {
        var warehouse =
            await _warehouseService.CreateAsync(dto);

        return CreatedAtAction(
            nameof(GetById),
            new { id = warehouse.WarehouseID },
            warehouse);
    }
    [Authorize(Roles = "Admin")]
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateWarehouseDto dto)
    {
        var warehouse =
            await _warehouseService.UpdateAsync(
                id,
                dto);

        return Ok(warehouse);
    }
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _warehouseService.DeleteAsync(id);

        return NoContent();
    }

    [Authorize(Roles = "Admin")]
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
    
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateWarehouseDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(
            await _warehouseService.CreateAsync(
                dto,
                cancellationToken));
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateWarehouseDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(
            await _warehouseService.UpdateAsync(
                id,
                dto,
                cancellationToken));
    }
}