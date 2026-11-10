using Ecommerce.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers;

// Mọi endpoint theo shipment đều kiểm tra shipment thuộc order + warehouse trên route.
[ApiController]
[Route("api/warehouse/orders/{orderId:int}/warehouses/{warehouseId:int}/packing")]
[Authorize(Roles = "Admin,Warehouse")]
public class WarehousePackingController : ControllerBase
{
    private readonly IPackingService _packingService;
    private readonly IShipmentTrackingService _trackingService;

    public WarehousePackingController(
        IPackingService packingService,
        IShipmentTrackingService trackingService)
    {
        _packingService = packingService;
        _trackingService = trackingService;
    }

    // =========================================================
    // ORDER WAREHOUSE PACKING
    // =========================================================

    [HttpGet]
    [ProducesResponseType<PackingDetailDto>(StatusCodes.Status200OK)]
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
    [ProducesResponseType<List<ShipmentDto>>(StatusCodes.Status200OK)]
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

    // Shipment của warehouse cần mua lại label
    [HttpGet("shipments/need-replacement")]
    [ProducesResponseType<List<ShipmentReplacementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShipmentsNeedReplacement(
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .GetShipmentsNeedReplacementAsync(
                warehouseId,
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("shipments/{shipmentId:int}")]
    [ProducesResponseType<ShipmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .GetShipmentAsync(
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    // Hành trình hãng vận chuyển của một kiện giao (webhook / đối soát ghi vào), mới nhất trước. Nhân viên kho xem được
    // kho mình (kể cả dòng sự cố của hãng, khách không thấy dòng đó).
    [HttpGet("shipments/{shipmentId:int}/tracking")]
    [ProducesResponseType<List<ShipmentTrackingEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShipmentTracking(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var events = await _trackingService.GetAllShippingTrackingEventsAsync(shipmentId);
        return Ok(events
            .OrderByDescending(x => x.OccuredAt)
            .ThenByDescending(x => x.Id)
            .Select(ShipmentTrackingEventDto.From)
            .ToList());
    }

    [HttpPost("shipments")]
    [ProducesResponseType<ShipmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateShipment(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var result = await _packingService
            .CreateShipmentAsync(
                orderId,
                warehouseId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("shipments/{shipmentId:int}")]
    [ProducesResponseType<ShipmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] UpdateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .UpdateShipmentAsync(
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpDelete("shipments/{shipmentId:int}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .DeleteShipmentAsync(
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments/{shipmentId:int}/split")]
    [ProducesResponseType<List<ShipmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SplitShipment(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] SplitShipmentDto request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .SplitShipmentAsync(
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }

    // Xác nhận đóng gói xong → shipment bị khóa, chuyển sang mua label
    [HttpPost("shipments/{shipmentId:int}/confirm-packing")]
    [ProducesResponseType<ShipmentManagementModelData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmPacking(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .ConfirmPackingShipmentAsync(
                shipmentId,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL
    // =========================================================

    [HttpGet("shipments/{shipmentId:int}/parcels")]
    [ProducesResponseType<List<ParcelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetParcels(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .GetParcelsAsync(
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    [HttpGet("shipments/{shipmentId:int}/parcels/{parcelId:int}")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .GetParcelAsync(
                shipmentId,
                parcelId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments/{shipmentId:int}/parcels")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] CreateParcelRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .CreateParcelAsync(
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("shipments/{shipmentId:int}/parcels/{parcelId:int}")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        [FromBody] UpdateParcelRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .UpdateParcelAsync(
                shipmentId,
                parcelId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpDelete("shipments/{shipmentId:int}/parcels/{parcelId:int}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .DeleteParcelAsync(
                shipmentId,
                parcelId,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL ITEMS
    // =========================================================

    [HttpGet("shipments/{shipmentId:int}/parcels/{parcelId:int}/items")]
    [ProducesResponseType<List<ParcelItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetParcelItems(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .GetParcelItemsAsync(
                shipmentId,
                parcelId,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL SPLIT / MERGE
    // =========================================================

    [HttpPost("shipments/{shipmentId:int}/parcels/{parcelId:int}/split")]
    [ProducesResponseType<List<ParcelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SplitParcel(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        [FromBody] SplitParcelRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .SplitParcelAsync(
                shipmentId,
                parcelId,
                request,
                cancellationToken);

        return Ok(result);
    }

    // P4: quét mã (mã vạch hoặc SKU) của 1 sản phẩm bỏ vào kiện; sai hàng / quét dư → 400
    [HttpPost("shipments/{shipmentId:int}/parcels/{parcelId:int}/scan")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ScanParcelItem(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        ScanParcelItemRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        return Ok(await _packingService.ScanParcelItemAsync(shipmentId, parcelId, request, cancellationToken));
    }

    [HttpDelete("shipments/{shipmentId:int}/parcels/{parcelId:int}/scan")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetParcelScans(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        return Ok(await _packingService.ResetParcelScansAsync(shipmentId, parcelId, cancellationToken));
    }

    [HttpPost("shipments/{shipmentId:int}/parcels/merge")]
    [ProducesResponseType<List<ParcelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MergeParcels(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] MergeParcelRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .MergeParcelsAsync(
                shipmentId,
                request,
                cancellationToken);

        return Ok(result);
    }


    // =========================================================
    // PARCEL SPEC
    // =========================================================

    [HttpPut("shipments/{shipmentId:int}/parcels/{parcelId:int}/spec")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateParcelSpec(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        [FromBody] UpdateParcelSpecRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .UpdateParcelSpecAsync(
                shipmentId,
                parcelId,
                request,
                cancellationToken);

        return Ok(result);
    }

    // Dùng quy cách mặc định: bỏ kích thước kho đã nhập tay, tính lại từ PackagingSpec của hàng trong kiện
    [HttpDelete("shipments/{shipmentId:int}/parcels/{parcelId:int}/spec")]
    [ProducesResponseType<ParcelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetParcelSpec(
        int orderId,
        int warehouseId,
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        return Ok(await _packingService.ResetParcelSpecAsync(shipmentId, parcelId, cancellationToken));
    }

    // =========================================================
    // SHIPPING RATE + LABEL
    // =========================================================

    [HttpPost("shipments/{shipmentId:int}/rates")]
    [ProducesResponseType<ShipmentManagementModelData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRates(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .GetRatesAsync(
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    // admin kho chọn rate để mua label
    [HttpPut("shipments/{shipmentId:int}/select-rate")]
    [ProducesResponseType<ShipmentManagementModelData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SelectShippingRate(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] SelectShippingRateRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .SelectShippingRateAsync(
                shipmentId,
                request.RateId,
                cancellationToken);

        return Ok(result);
    }

    [HttpPost("shipments/{shipmentId:int}/buy-label")]
    [ProducesResponseType<ShipmentManagementModelData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BuyLabel(
        int orderId,
        int warehouseId,
        int shipmentId,
        [FromBody] SelectShippingRateRequest request,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .BuyLabelAsync(
                shipmentId,
                request.RateId,
                cancellationToken);

        return Ok(result);
    }

    // Shipment PurchaseInProgress (mua label không rõ kết quả / lưu thất bại): hỏi provider (chỉ đọc)
    // rồi ghi nhận label hoặc trả quyền mua. Không mua label.
    [HttpPost("shipments/{shipmentId:int}/reconcile-label")]
    [ProducesResponseType<ShipmentManagementModelData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReconcileLabel(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        var result = await _packingService
            .ReconcileLabelPurchaseAsync(
                shipmentId,
                cancellationToken);

        return Ok(result);
    }

    // Hủy nhãn khi hãng chưa lấy hàng (đặt nhầm, hãng không có tài xế, đổi hãng): kiện về "đã đóng gói" để mua lại
    [HttpPost("shipments/{shipmentId:int}/void-label")]
    [ProducesResponseType<ShipmentManagementModelData>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VoidLabel(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken)
    {
        await _packingService.EnsureShipmentScopeAsync(
            orderId, warehouseId, shipmentId, cancellationToken);

        return Ok(await _packingService.VoidLabelAsync(shipmentId, cancellationToken));
    }
}
