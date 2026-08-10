using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class WarehouseController : ControllerBase
{
    private readonly IWarehouseService _warehouseService;

    public WarehouseController(
        IWarehouseService warehouseService)
    {
        _warehouseService = warehouseService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var warehouses =
            await _warehouseService.GetAllAsync();

        return Ok(warehouses);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var warehouse =
            await _warehouseService.GetByIdAsync(id);

        return Ok(warehouse);
    }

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

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _warehouseService.DeleteAsync(id);

        return NoContent();
    }
}