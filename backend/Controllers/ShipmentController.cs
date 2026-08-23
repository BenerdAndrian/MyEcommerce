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
    private readonly IShippingService _ShipmentService;

    public ShipmentController(IShippingService ShipmentService)
    {
        _ShipmentService = ShipmentService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{orderId}")]
    public async Task<IActionResult> GetOrderShipmentsAsync(int orderId)
    {
        var Shipments = await _ShipmentService.GetOrderShipmentsAsync(orderId);
        return Ok(Shipments);
    }


    [HttpGet("shippingMethods")]
    public async Task<IActionResult> GetAllShippingMethods()
    {
        var shippingMethods = await _ShipmentService.GetAllShippingMethods();
        return Ok(shippingMethods);
    }

    //chọn method
    // [HttpPost("shippingMethod/{shippingMethodId}")]
    // public async Task<IActionResult> SelectShippingMethod(int shippingMethodId)
    // {
    //     var shippingMethods = await _ShipmentService.SelectShippingMethod(shippingMethodId);
    //     return Ok(shippingMethods);
    // }
    [Authorize(Roles = "Admin")]
    [HttpPatch("shippingMethod/{shippingMethodId}/active")]
    public async Task<IActionResult> UpdateShippingMethodActive(int shippingMethodId)
    {
        await _ShipmentService.UpdateShippingMethodActive(shippingMethodId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("shippingMethod/{shippingMethodId}/deactive")]
    public async Task<IActionResult> UpdateShippingMethodDeActive(int shippingMethodId)
    {
        await _ShipmentService.UpdateShippingMethodDeActive(shippingMethodId);
        return Ok();
    }


    [HttpGet("shippingProviders")]
    public async Task<IActionResult> GetAllSupportedShippingProvider()
    {
        var shippingProviders = await _ShipmentService.GetAllShippingProviders();
        return Ok(shippingProviders);
    }

    [Authorize(Roles = "Customer,Admin")]
    [HttpGet("ShipmentTrackingEvents/{orderID}")]
    public async Task<IActionResult> GetShipmentTrackingEventsByOrderID(int orderID)
    {
        var shipmenTrackingEvents = await _ShipmentService.GetAllShippingTrackingEvents(orderID);
        return Ok(shipmenTrackingEvents);
    }

    // [HttpGet("ShipmentDetails/{ShipmentId}")]
    // public async Task<IActionResult> GetShipmentDetailsByShipmentId(int ShipmentId)
    // {
    //     var shipmentDetails = await _ShipmentService.GetShipmentDetailsByShipmentId(ShipmentId);
    //     return Ok(shipmentDetails);
    // }
}