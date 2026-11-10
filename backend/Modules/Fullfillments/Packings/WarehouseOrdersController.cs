using Ecommerce.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers;

// GET api/warehouse/orders?warehouseId=&statuses=Packing&statuses=PackingConfirmed&search={orderId}&currentPage=&pageSize=
// Mở một dòng → api/warehouse/orders/{orderId}/warehouses/{warehouseId}/packing (WarehousePackingController)
[ApiController]
[Route("api/warehouse/orders")]
[Authorize(Roles = "Admin,Warehouse")]
public class WarehouseOrdersController : ControllerBase
{
    private readonly IPackingService _packingService;

    public WarehouseOrdersController(IPackingService packingService)
    {
        _packingService = packingService;
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<WarehouseOrderQueueItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQueue([FromQuery] WarehouseOrderQueryDto request, CancellationToken cancellationToken)
    {
        return Ok(await _packingService.GetWarehouseOrdersAsync(request, cancellationToken));
    }
}
