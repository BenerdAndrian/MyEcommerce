using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
//get api/Shipment (admin)
//put api/Shipment/ShipmentID


public class ShipmentController : ControllerBase
{
    private readonly IShipmentService _ShipmentService;

    public ShipmentController(IShipmentService ShipmentService)
    {
        _ShipmentService = ShipmentService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetOrderShipmentsAsync()
    {
        var Shipments = await _ShipmentService.GetOrderShipmentsAsync(); 
        return Ok(Shipments);
    }

    [HttpPut("{ShipmentId}")]
    public async Task<IActionResult> UpdateOrderShipmentAsync(int ShipmentId)
    {
        await _ShipmentService.UpdateOrderShipment(ShipmentId);
        return Ok();
    }


}