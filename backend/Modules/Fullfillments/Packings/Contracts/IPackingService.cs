namespace Ecommerce.Application.Interfaces.Services;

// Đóng gói tại warehouse: các thao tác trên shipment/parcel đều theo
// OrderWarehouseShipmentId (shipmentId). Controller kiểm tra shipment thuộc
// order/warehouse trên route bằng EnsureShipmentScopeAsync.
public interface IPackingService
{
    // =========================================================
    // ORDER WAREHOUSE PACKING
    // =========================================================

    Task<PackingDetailDto> GetPackingDetailAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken);

    Task EnsureShipmentScopeAsync(
        int orderId,
        int warehouseId,
        int shipmentId,
        CancellationToken cancellationToken);


    // =========================================================
    // SHIPMENT
    // =========================================================

    Task<List<ShipmentDto>> GetShipmentsAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken);

    Task<ShipmentDto> GetShipmentAsync(
        int shipmentId,
        CancellationToken cancellationToken);

    Task<ShipmentDto> CreateShipmentAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken);

    Task<ShipmentDto> UpdateShipmentAsync(
        int shipmentId,
        UpdateShipmentRequest request,
        CancellationToken cancellationToken);

    Task<bool> DeleteShipmentAsync(
        int shipmentId,
        CancellationToken cancellationToken);

    Task<List<ShipmentDto>> SplitShipmentAsync(
        int shipmentId,
        SplitShipmentDto request,
        CancellationToken cancellationToken);

    Task<ShipmentManagementModelData> ConfirmPackingShipmentAsync(
        int shipmentId,
        CancellationToken cancellationToken);


    // =========================================================
    // PARCEL
    // =========================================================

    Task<List<ParcelDto>> GetParcelsAsync(
        int shipmentId,
        CancellationToken cancellationToken);

    Task<ParcelDto> GetParcelAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);

    Task<ParcelDto> CreateParcelAsync(
        int shipmentId,
        CreateParcelRequest request,
        CancellationToken cancellationToken);

    Task<ParcelDto> UpdateParcelAsync(
        int shipmentId,
        int parcelId,
        UpdateParcelRequest request,
        CancellationToken cancellationToken);

    Task<bool> DeleteParcelAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);

    Task<List<ParcelItemDto>> GetParcelItemsAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);

    Task<List<ParcelDto>> SplitParcelAsync(
        int shipmentId,
        int parcelId,
        SplitParcelRequest request,
        CancellationToken cancellationToken);

    Task<List<ParcelDto>> MergeParcelsAsync(
        int shipmentId,
        MergeParcelRequest request,
        CancellationToken cancellationToken);

    Task<ParcelDto> UpdateParcelSpecAsync(
        int shipmentId,
        int parcelId,
        UpdateParcelSpecRequest request,
        CancellationToken cancellationToken);

    // Bỏ kích thước nhập tay → quy cách mặc định tính từ PackagingSpec
    Task<ParcelDto> ResetParcelSpecAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);


    // =========================================================
    // SHIPPING RATE + LABEL
    // =========================================================

    Task<ShipmentManagementModelData> GetRatesAsync(
        int shipmentId,
        CancellationToken cancellationToken);

    Task<ShipmentManagementModelData> SelectShippingRateAsync(
        int shipmentId,
        string rateId,
        CancellationToken cancellationToken);

    Task<ShipmentManagementModelData> BuyLabelAsync(
        int shipmentId,
        string rateId,
        CancellationToken cancellationToken);

    // Shipment của warehouse cần mua lại label
    // Đối soát shipment PurchaseInProgress với provider (chỉ đọc ở provider)
    Task<ShipmentManagementModelData> ReconcileLabelPurchaseAsync(
        int shipmentId,
        CancellationToken cancellationToken);

    // Hủy nhãn đã mua khi hãng chưa lấy hàng (đặt nhầm, hãng không có tài xế, đổi hãng): hủy ở hãng rồi kiện về
    // "đã đóng gói" để báo giá / mua lại. Hãng từ chối hủy → 400, không đổi gì.
    Task<ShipmentManagementModelData> VoidLabelAsync(
        int shipmentId,
        CancellationToken cancellationToken);
    Task<List<ShipmentReplacementDto>> GetShipmentsNeedReplacementAsync(
        int warehouseId,
        CancellationToken cancellationToken);

    // Hàng đợi đơn của các kho người dùng được xem (GET api/warehouse/orders)
    Task<PagedResult<WarehouseOrderQueueItemDto>> GetWarehouseOrdersAsync(
        WarehouseOrderQueryDto request,
        CancellationToken cancellationToken);

    // P4: quét mã xác nhận đúng hàng trong kiện
    Task<ParcelDto> ScanParcelItemAsync(
        int shipmentId,
        int parcelId,
        ScanParcelItemRequest request,
        CancellationToken cancellationToken);

    Task<ParcelDto> ResetParcelScansAsync(
        int shipmentId,
        int parcelId,
        CancellationToken cancellationToken);
}
