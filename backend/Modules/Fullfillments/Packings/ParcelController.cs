using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers;

[ApiController]
[Route("api/warehouse/orders/{orderId:int}/warehouses/{warehouseId:int}/packing")]
[Authorize(Roles = "Admin,Warehouse")]

public class WarehousePackingController : ControllerBase
{
    private readonly IPackingService _packingService;

    public WarehousePackingController(
        IPackingService packingService)
    {
        _packingService = packingService;
    }

    // =========================================================
    // ORDER WAREHOUSE PACKING
    // =========================================================

    [HttpGet]
    public async Task<IActionResult> GetPackingDetail(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetPackingDetailAsync(
                orderId,
                warehouseId,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // SHIPMENT
    // =========================================================

    [HttpGet("shipments")]
    public async Task<IActionResult> GetShipments(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetShipmentsAsync(
                orderId,
                warehouseId,
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("shipments/{shipmentId:int}")]
    public async Task<IActionResult> GetShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetShipmentAsync(
                orderId,
                warehouseId,
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments")]
    public async Task<IActionResult> CreateShipment(
        int orderId,
        int warehouseId,
        [FromBody] CreateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .CreateShipmentAsync(
                orderId,
                warehouseId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("shipments/{shipmentId:int}")]
    public async Task<IActionResult> UpdateShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] UpdateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .UpdateShipmentAsync(
                orderId,
                warehouseId,
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpDelete("shipments/{shipmentId:int}")]
    public async Task<IActionResult> DeleteShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .DeleteShipmentAsync(
                orderId,
                warehouseId,
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments/{shipmentId:int}/split")]
    public async Task<IActionResult> SplitShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] SplitShipmentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .SplitShipmentAsync(
                orderId,
                warehouseId,
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL
    // =========================================================

    [HttpGet("shipments/{shipmentId:int}/parcels")]
    public async Task<IActionResult> GetParcels(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetParcelsAsync(
                orderId,
                warehouseId,
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("shipments/{shipmentId:int}/parcels/{parcelId:int}")]
    public async Task<IActionResult> GetParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetParcelAsync(
                orderId,
                warehouseId,
                shipmentId,
                parcelId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments/{shipmentId:int}/parcels")]
    public async Task<IActionResult> CreateParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] CreateParcelRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .CreateParcelAsync(
                orderId,
                warehouseId,
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("shipments/{shipmentId:int}/parcels/{parcelId:int}")]
    public async Task<IActionResult> UpdateParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        [FromBody] UpdateParcelRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .UpdateParcelAsync(
                orderId,
                warehouseId,
                shipmentId,
                parcelId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpDelete("shipments/{shipmentId:int}/parcels/{parcelId:int}")]
    public async Task<IActionResult> DeleteParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .DeleteParcelAsync(
                orderId,
                warehouseId,
                shipmentId,
                parcelId,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL ITEMS
    // =========================================================

    [HttpGet("shipments/{shipmentId:int}/parcels/{parcelId:int}/items")]
    public async Task<IActionResult> GetParcelItems(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetParcelItemsAsync(
                orderId,
                warehouseId,
                shipmentId,
                parcelId,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL SPLIT / MERGE
    // =========================================================

    [HttpPost("shipments/{shipmentId:int}/parcels/{parcelId:int}/split")]
    public async Task<IActionResult> SplitParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        [FromBody] SplitParcelRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .SplitParcelAsync(
                orderId,
                warehouseId,
                shipmentId,
                parcelId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments/{shipmentId:int}/parcels/merge")]
    public async Task<IActionResult> MergeParcels(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] MergeParcelsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .MergeParcelsAsync(
                orderId,
                warehouseId,
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL SPEC
    // =========================================================

    [HttpPut("shipments/{shipmentId:int}/parcels/{parcelId:int}/spec")]
    public async Task<IActionResult> UpdateParcelSpec(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        [FromBody] UpdateParcelSpecRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .UpdateParcelSpecAsync(
                orderId,
                warehouseId,
                shipmentId,
                parcelId,
                request,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // SHIPPING RATE
    // =========================================================

    [HttpPost("shipments/{shipmentId:int}/rates")]
    public async Task<IActionResult> GetRates(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetRatesAsync(
                orderId,
                warehouseId,
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("shipments/{shipmentId:int}/shipping-method")]
    public async Task<IActionResult> SelectShippingMethod(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] SelectShippingMethodRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .SelectShippingMethodAsync(
                orderId,
                warehouseId,
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // LABEL
    // =========================================================

   [HttpPost("shipments/{shipmentId}/buy-label")]
[Authorize(Roles = "Admin,Warehouse")]
public async Task<IActionResult> BuyLabel(
    int OrderWarehouseShipmentId,
    string rateId,
    CancellationToken cancellationToken)
{
    var result =
        await _packingService.BuyLabelAsync(
            OrderWarehouseShipmentId,
            rateId,
            cancellationToken);

    return Ok(result);
}
    }

 [HttpGet("shipments/{orderWarehouseShipmentId}")]
[Authorize(Roles = "Admin,Warehouse")]
public async Task<IActionResult>
    GetShipmentManagement(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken)
{
    var result =
        await _packingService
            .GetShipmentManagementAsync(
                orderWarehouseShipmentId,
                cancellationToken);

    return Ok(result);
}

[HttpGet("shipments/need-replacement")]
[Authorize(Roles = "Admin,Warehouse")]
public async Task<IActionResult>
    GetShipmentsNeedReplacement()
{
    var result =
        await _packingService
            .GetShipmentsNeedReplacementAsync();

    return Ok(result);
}

//admin kho chọn rate để buy
[HttpPut("shipments/{shipmentId}/select-rate")]
[Authorize(Roles = "Admin,Warehouse")]
public async Task<IActionResult> SelectShippingRate(
    int shipmentId,
    [FromBody] string rateId ,
    CancellationToken cancellationToken)
{
    var result =
        await _packingService.SelectShippingRateAsync(
            shipmentId,
            rateId,
            cancellationToken);

    return Ok(result);
}
}