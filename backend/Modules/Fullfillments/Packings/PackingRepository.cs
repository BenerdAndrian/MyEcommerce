using ef;
using Microsoft.EntityFrameworkCore;

public class PackingRepository : IPackingRepository
{
    private readonly StoreDbContext _context;

    public PackingRepository(StoreDbContext context)
    {
        _context = context;
    }

    public async Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken)
    {
        return await _context.Set<OrderWarehouse>()
            .Include(x => x.Order)
            .Include(x => x.Warehouse)
            .Include(x => x.Items)
                .ThenInclude(x => x.OrderItem)
                    .ThenInclude(x => x.ProductVariants)
                        .ThenInclude(x => x.Product)
            // s15r: add-on của dòng (quy cách đóng gói theo add-on)
            .Include(x => x.Items)
                .ThenInclude(x => x.OrderItem)
                    .ThenInclude(x => x.AddOns)
            .Include(x => x.Shipments)
                .ThenInclude(x => x.Parcels)
                    .ThenInclude(x => x.ParcelItems)
                        .ThenInclude(x => x.ProductVariant)
                            .ThenInclude(x => x.Product)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.Id == orderWarehouseId,
                cancellationToken);
    }

    public Task<OrderWarehouse?> GetOrderWarehouseForPackingAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken)
    {
        return GetOrderWarehouseAsync(orderWarehouseId, cancellationToken);
    }

    public async Task<bool> TryClaimLabelPurchaseAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken)
    {
        var claimed = await _context.Set<OrderWarehouseShipment>()
            .Where(x =>
                x.Id == orderWarehouseShipmentId &&
                x.LabelPurchaseStatus != LabelPurchaseStatus.Purchased &&
                x.LabelPurchaseStatus != LabelPurchaseStatus.PurchaseInProgress &&
                // Shipment/đơn vừa bị hủy (entity caller đã load có thể cũ): không mua label. Điều kiện trên
                // cột của chính dòng được UPDATE: nếu lệnh hủy đang giữ khóa dòng này, câu lệnh chờ rồi
                // xét lại trên giá trị đã commit (Cancelled) → không claim.
                x.Status != OrderWarehouseShipmentStatus.Cancelled &&
                x.OrderWarehouse.Order.OrderFulfillmentStatus != OrderFulfillmentStatus.Cancelled)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LabelPurchaseStatus, LabelPurchaseStatus.PurchaseInProgress)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken);

        return claimed == 1;
    }

    public async Task ReleaseLabelPurchaseClaimAsync(
        int orderWarehouseShipmentId,
        LabelPurchaseStatus releaseTo,
        CancellationToken cancellationToken)
    {
        await _context.Set<OrderWarehouseShipment>()
            .Where(x =>
                x.Id == orderWarehouseShipmentId &&
                x.LabelPurchaseStatus == LabelPurchaseStatus.PurchaseInProgress)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LabelPurchaseStatus, releaseTo)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken);
    }

    public async Task<OrderWarehouseShipment?> GetShipmentForPackingAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken)
    {
        return await _context.Set<OrderWarehouseShipment>()
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Order)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Items)
                    .ThenInclude(x => x.OrderItem)
                        .ThenInclude(x => x.ProductVariants)
                            .ThenInclude(x => x.Product)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Items)
                    .ThenInclude(x => x.OrderItem)
                        .ThenInclude(x => x.AddOns)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
                    .ThenInclude(x => x.Country)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
                    .ThenInclude(x => x.Province)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
                    .ThenInclude(x => x.Ward)
            .Include(x => x.Parcels)
                .ThenInclude(x => x.ParcelItems)
                    .ThenInclude(x => x.ProductVariant)
                        .ThenInclude(x => x.Product)
            .Include(x => x.Parcels)
                .ThenInclude(x => x.ParcelItems)
                    .ThenInclude(x => x.OrderWarehouseItem)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.Id == orderWarehouseShipmentId,
                cancellationToken);
    }

    public async Task<es.Order?> GetOrderForStatusRecalculationAsync(
        int orderId,
        CancellationToken cancellationToken)
    {
        return await _context.Set<es.Order>()
            .Include(x => x.OrderWarehouses)
                .ThenInclude(x => x.Shipments)
                    .ThenInclude(x => x.Parcels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.Id == orderId,
                cancellationToken);
    }

    public void RemoveParcel(Parcel parcel)
    {
        _context.Set<Parcel>().Remove(parcel);
    }

    public async Task<bool> TryAddScannedQuantityAsync(int parcelItemId, int quantity, CancellationToken cancellationToken) =>
        await _context.Set<ParcelItem>()
            .Where(x => x.Id == parcelItemId && x.ScannedQuantity + quantity <= x.Quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ScannedQuantity, x => x.ScannedQuantity + quantity), cancellationToken) == 1;

    public async Task ResetScannedQuantityAsync(int parcelId, CancellationToken cancellationToken) =>
        await _context.Set<ParcelItem>()
            .Where(x => EF.Property<int?>(x, "ParcelId") == parcelId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ScannedQuantity, 0), cancellationToken);

    public void RemoveParcelItem(ParcelItem parcelItem)
    {
        _context.Set<ParcelItem>().Remove(parcelItem);
    }

    public void RemoveParcelProvider(
        OrderWarehouseShipmentParcelProvider parcelProvider)
    {
        _context.Set<OrderWarehouseShipmentParcelProvider>()
            .Remove(parcelProvider);
    }

    // Hàng đợi kho: một dòng / OrderWarehouse, chiếu thẳng sang DTO trong SQL (không load đồ thị đơn).
    // warehouseIds null = mọi kho (Admin xem). Đơn chưa xác nhận / đã hủy không vào hàng đợi.
    public async Task<PagedResult<WarehouseOrderQueueItemDto>> QueryWarehouseOrdersAsync(
        WarehouseOrderQueryDto request,
        IReadOnlyCollection<int>? warehouseIds,
        CancellationToken cancellationToken)
    {
        var query = _context.Set<OrderWarehouse>().AsNoTracking()
            .Where(x =>
                x.Order.OrderFulfillmentStatus != OrderFulfillmentStatus.PendingConfirmation &&
                x.Order.OrderFulfillmentStatus != OrderFulfillmentStatus.Cancelled &&
                x.TotalQuantity > 0)   // OrderWarehouse chỉ chứa shipment after-sale: không phải việc giao đơn
            .ApplyFilter(warehouseIds != null, x => warehouseIds!.Contains(x.WarehouseId))
            .ApplyFilter(request.WarehouseId != null, x => x.WarehouseId == request.WarehouseId);

        if (request.Statuses is { Count: > 0 })
        {
            var statuses = request.Statuses;
            query = query.Where(x => statuses.Contains(x.Status));
        }
        else
        {
            query = query.Where(x =>
                x.Status == OrderWarehouseStatus.Packing ||
                x.Status == OrderWarehouseStatus.PackingConfirmed ||
                x.Shipments.Any(s => s.AftersaleId == null && s.LabelPurchaseStatus == LabelPurchaseStatus.NeedsReplacement));
        }

        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search) && int.TryParse(search, out var orderId))
            query = query.Where(x => x.OrderId == orderId);

        // FIFO: đơn cũ nhất trước (Descending=true để xem mới nhất trước)
        query = request.Descending
            ? query.OrderByDescending(x => x.Order.CreatedAt).ThenByDescending(x => x.Id)
            : query.OrderBy(x => x.Order.CreatedAt).ThenBy(x => x.Id);

        return await query
            .Select(x => new WarehouseOrderQueueItemDto
            {
                OrderWarehouseId = x.Id,
                OrderId = x.OrderId,
                WarehouseId = x.WarehouseId,
                WarehouseName = x.Warehouse.WarehouseName,
                Status = x.Status,
                OrderStatus = x.Order.OrderFulfillmentStatus,
                OrderCreatedAt = x.Order.CreatedAt,
                ReceiverName = x.Order.ReceiverName,
                ShippingProvinceName = x.Order.ShippingProvinceName,
                TotalQuantity = x.TotalQuantity,
                ShipmentCount = x.Shipments.Count(s => s.AftersaleId == null && s.Status != OrderWarehouseShipmentStatus.Cancelled),
                ShipmentsWithoutLabel = x.Shipments.Count(s =>
                    s.AftersaleId == null &&
                    s.Status != OrderWarehouseShipmentStatus.Cancelled &&
                    (s.LabelPurchaseStatus == LabelPurchaseStatus.NotPurchased || s.LabelPurchaseStatus == LabelPurchaseStatus.Failed)),
                ShipmentsNeedingReplacement = x.Shipments.Count(s =>
                    s.AftersaleId == null && s.LabelPurchaseStatus == LabelPurchaseStatus.NeedsReplacement)
            })
            .ToPagedResultAsync(request.CurrentPage, request.PageSize);
    }
}
