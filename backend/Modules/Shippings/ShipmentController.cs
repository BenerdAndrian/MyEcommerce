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
    // TODO: GetOrderShipmentsAsync vẫn dùng IShippingService (đã xóa) - chờ quyết định về Shipment entity
    private readonly IShippingService _ShipmentService;
    private readonly IShippingMethodService _shippingMethodService;
    private readonly IShippingProviderService _shippingProviderService;
    private readonly IShipmentTrackingService _shipmentTrackingService;

    public ShipmentController(
        IShippingService ShipmentService,
        IShippingMethodService shippingMethodService,
        IShippingProviderService shippingProviderService,
        IShipmentTrackingService shipmentTrackingService)
    {
        _ShipmentService = ShipmentService;
        _shippingMethodService = shippingMethodService;
        _shippingProviderService = shippingProviderService;
        _shipmentTrackingService = shipmentTrackingService;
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
        var shippingMethods = await _shippingMethodService.GetAllShippingMethodsAsync();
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
        await _shippingMethodService.UpdateShippingMethodActiveAsync(shippingMethodId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("shippingMethod/{shippingMethodId}/deactive")]
    public async Task<IActionResult> UpdateShippingMethodDeActive(int shippingMethodId)
    {
        await _shippingMethodService.UpdateShippingMethodDeActiveAsync(shippingMethodId);
        return Ok();
    }


    [HttpGet("shippingProviders")]
    public async Task<IActionResult> GetAllSupportedShippingProvider()
    {
        var shippingProviders = await _shippingProviderService.GetAllShippingProvidersAsync();
        return Ok(shippingProviders);
    }

    [Authorize(Roles = "Customer,Admin")]
    [HttpGet("ShipmentTrackingEvents/{orderID}")]
    public async Task<IActionResult> GetShipmentTrackingEventsByOrderID(int orderID)
    {
        var shipmenTrackingEvents = await _shipmentTrackingService.GetAllShippingTrackingEventsAsync(orderID);
        return Ok(shipmenTrackingEvents);
    }

    // [HttpGet("ShipmentDetails/{ShipmentId}")]
    // public async Task<IActionResult> GetShipmentDetailsByShipmentId(int ShipmentId)
    // {
    //     var shipmentDetails = await _ShipmentService.GetShipmentDetailsByShipmentId(ShipmentId);
    //     return Ok(shipmentDetails);
    // }
}