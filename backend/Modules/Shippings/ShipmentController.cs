using System.Security.Claims;
using Ecommerce.Application.Features.Shipping.Shipments;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]

public class ShipmentController : ControllerBase
{
    private readonly IShipmentService _shipmentService;
    private readonly IShippingMethodService _shippingMethodService;
    private readonly IShippingProviderService _shippingProviderService;
    private readonly IShipmentTrackingService _shipmentTrackingService;

    public ShipmentController(
        IShipmentService shipmentService,
        IShippingMethodService shippingMethodService,
        IShippingProviderService shippingProviderService,
        IShipmentTrackingService shipmentTrackingService)
    {
        _shipmentService = shipmentService;
        _shippingMethodService = shippingMethodService;
        _shippingProviderService = shippingProviderService;
        _shipmentTrackingService = shipmentTrackingService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{orderId}")]
    public async Task<IActionResult> GetOrderShipmentsAsync(int orderId)
    {
        var Shipments = await _shipmentService.GetOrderShipmentsAsync(orderId);
        return Ok(Shipments);
    }


    [HttpGet("shippingMethods")]
    public async Task<IActionResult> GetAllShippingMethods()
    {
        var shippingMethods = await _shippingMethodService.GetAllShippingMethodsAsync();
        return Ok(shippingMethods);
    }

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

    // Công tắc toàn cục của hãng: tắt → không kho nào báo giá qua hãng này (ShippingProviderAvailability)
    [Authorize(Roles = "Admin")]
    [HttpPatch("shippingProviders/{shippingProviderId}/active")]
    public async Task<IActionResult> UpdateShippingProviderActive(int shippingProviderId)
    {
        await _shippingProviderService.UpdateShippingProviderActiveAsync(shippingProviderId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("shippingProviders/{shippingProviderId}/deactive")]
    public async Task<IActionResult> UpdateShippingProviderDeActive(int shippingProviderId)
    {
        await _shippingProviderService.UpdateShippingProviderDeActiveAsync(shippingProviderId);
        return Ok();
    }

    [Authorize(Roles = "Customer,Admin")]
    [HttpGet("ShipmentTrackingEvents/{orderID}")]
    public async Task<IActionResult> GetShipmentTrackingEventsByOrderID(int orderID)
    {
        var shipmenTrackingEvents = await _shipmentTrackingService.GetOrderTrackingEventsAsync(orderID);
        return Ok(shipmenTrackingEvents);
    }
}