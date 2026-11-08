using InteractHub.Api.Infrastructure.Redis;
namespace Ecommerce.Application.Services;

// Hủy nhãn của shipment đơn hàng khi hãng CHƯA lấy hàng (đặt nhầm, hãng không có tài xế nhận, muốn đổi hãng / dịch vụ).
// Hủy ở đúng hãng đã bán (IShipmentLabelVoidService, dùng chung với after-sale và yêu cầu hủy đơn) → kiện về "đã đóng gói",
// tóm tắt kho / trạng thái đơn tính lại → báo giá và mua nhãn mới như bình thường. Hãng từ chối → 400, không đổi gì.
// Không đụng tồn kho (hàng chỉ thành "đã bán" khi kiện rời kho) và không đụng tiền của khách.
public partial class PackingService
{
    public async Task<ShipmentManagementModelData> VoidLabelAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment = await GetShipmentForPackingAsync(shipmentId, cancellationToken);
        await _warehouseScope.EnsureAsync(shipment.OrderWarehouse.WarehouseId, WarehouseAccess.Operate, cancellationToken);

        // Vận đơn after-sale có thao tác hủy riêng (kiểm nghiệp vụ đổi / trả)
        if (shipment.AftersaleId != null)
            throw new BadRequestException("Vận đơn đổi / trả hàng: hủy nhãn ở màn hình đổi / trả.");

        if (shipment.LabelPurchaseStatus == LabelPurchaseStatus.PurchaseInProgress)
            throw new ConflictException("Nhãn đang được mua hoặc chờ đối soát: đối soát trước khi hủy.");

        if (shipment.LabelPurchaseStatus != LabelPurchaseStatus.Purchased)
            throw new BadRequestException("Vận đơn chưa có nhãn để hủy.");

        if (shipment.Parcels.Any(x => x.Status != ParcelStatus.LabelPurchased))
            throw new BadRequestException("Hãng đã lấy hàng, không hủy nhãn được.");

        var result = await _labelVoider.VoidAsync(shipment, cancellationToken);
        if (!result.Success)
            throw new BadRequestException(result.ErrorMessage ?? "Hãng vận chuyển từ chối hủy nhãn.");

        shipment.Status = OrderWarehouseShipmentStatus.PackingConfirmed;
        shipment.ActualShippingRate = null;
        shipment.ActualShippingCurrency = null;
        shipment.UpdatedAt = DateTime.UtcNow;

        var orderWarehouse = await LoadOrderWarehouseOfShipmentAsync(shipment, cancellationToken);
        RecalculateOrderWarehouseSummary(orderWarehouse);
        await RecalculateOrderStatusesAsync(orderWarehouse.OrderId, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _redisService.DeleteAsync(RedisKeys.ShipmentManagement(shipment.Id));

        _logger.LogInformation("Shipment {ShipmentId}: đã hủy nhãn ở {Provider}.", shipment.Id, shipment.ShippingProviderCode);

        return await BuildShipmentManagementAsync(shipment);
    }
}
