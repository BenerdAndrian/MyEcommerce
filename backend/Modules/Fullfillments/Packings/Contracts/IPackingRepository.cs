// Các truy vấn aggregate phục vụ đóng gói (load kèm navigation cần thiết, có tracking)
public interface IPackingRepository
{
    Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken);

    Task<OrderWarehouse?> GetOrderWarehouseForPackingAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken);

    Task<OrderWarehouseShipment?> GetShipmentForPackingAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken);

    // Order kèm toàn bộ OrderWarehouses -> Shipments -> Parcels (tracking),
    // để RecalculateStatuses tính status order trên đủ mọi warehouse
    Task<es.Order?> GetOrderForStatusRecalculationAsync(
        int orderId,
        CancellationToken cancellationToken);

    // Giành quyền mua label: UPDATE có điều kiện (1 câu lệnh, commit ngay, ngoài change tracker).
    // true = request này thắng; false = shipment đã mua/đang có request khác mua.
    Task<bool> TryClaimLabelPurchaseAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken);

    // Trả quyền khi chắc chắn provider KHÔNG bán label (chỉ khi đang PurchaseInProgress)
    Task ReleaseLabelPurchaseClaimAsync(
        int orderWarehouseShipmentId,
        LabelPurchaseStatus releaseTo,
        CancellationToken cancellationToken);

    void RemoveParcel(Parcel parcel);

    // ParcelItem dùng FK shadow (nullable) -> Remove khỏi collection chỉ set null,
    // phải xóa tường minh
    void RemoveParcelItem(ParcelItem parcelItem);

    // ⚙️ P4: cộng số đã quét có điều kiện (không vượt số trong kiện) bằng 1 UPDATE → 2 máy quét cùng lúc không đếm lố
    Task<bool> TryAddScannedQuantityAsync(int parcelItemId, int quantity, CancellationToken cancellationToken);

    Task ResetScannedQuantityAsync(int parcelId, CancellationToken cancellationToken);

    void RemoveParcelProvider(OrderWarehouseShipmentParcelProvider parcelProvider);

    Task<PagedResult<WarehouseOrderQueueItemDto>> QueryWarehouseOrdersAsync(
        WarehouseOrderQueryDto request,
        IReadOnlyCollection<int>? warehouseIds,
        CancellationToken cancellationToken);
}
