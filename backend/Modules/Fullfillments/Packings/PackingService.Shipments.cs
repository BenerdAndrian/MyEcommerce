using Ecommerce.Application.Interfaces.Services;
using InteractHub.Api.Infrastructure.Redis;
using es;

namespace Ecommerce.Application.Services;

// Chi tiết đóng gói của order warehouse + CRUD/split shipment
public partial class PackingService
{
    // =========================================================
    // ORDER WAREHOUSE PACKING
    // =========================================================

    public async Task<PackingDetailDto> GetPackingDetailAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var orderWarehouse =
            await GetOrderWarehouseForPackingOrThrowAsync(
                orderId,
                warehouseId,
                cancellationToken,
                WarehouseAccess.View);

        // Số lượng đã đóng gói theo từng OrderWarehouseItem
        var packedQuantities =
            GetPackedQuantities(orderWarehouse, null);

        var allocatedItems = orderWarehouse.Items
            .Select(x => MapOrderWarehouseItem(x, x.Quantity))
            .ToList();

        var packedItems = orderWarehouse.Items
            .Select(x =>
            {
                var packed = packedQuantities.GetValueOrDefault(x.Id);
                var variant = x.OrderItem?.ProductVariants;

                return new PackingItemDto
                {
                    ProductId = variant?.ProductID ?? 0,
                    ProductVariantId = x.ProductVariantId,
                    Sku = variant?.SKU ?? string.Empty,
                    ProductName = variant?.Product?.ProductName ?? string.Empty,
                    PromotionUnitPrice = x.OrderItem?.UnitPrice ?? 0,
                    AllocatedQuantity = x.Quantity,
                    PackedQuantity = packed,
                    RemainingQuantity = x.Quantity - packed,
                    ShippingPreference = x.CheckoutShippingType.ToString(),
                    CustomerNote = x.OrderItem?.CustomerNote,
                    AddOns = PackingAddOnDto.From(x.OrderItem)
                };
            })
            .Where(x => x.PackedQuantity > 0)
            .ToList();

        // Chỉ kiện giao của đơn; kiện đổi / trả (AftersaleId) xử lý ở màn after-sale, không phải việc đóng gói của đơn
        var outbound = OutboundShipments(orderWarehouse);

        var remainingItems = orderWarehouse.Items
            .Select(x => MapOrderWarehouseItem(
                x,
                x.Quantity - packedQuantities.GetValueOrDefault(x.Id)))
            .Where(x => x.Quantity > 0)
            .ToList();

        return new PackingDetailDto
        {
            OrderWarehouseId = orderWarehouse.Id,
            OrderId = orderWarehouse.OrderId,
            WarehouseId = orderWarehouse.WarehouseId,
            WarehouseName = orderWarehouse.Warehouse?.WarehouseName ?? string.Empty,
            Status = orderWarehouse.Status,
            TotalQuantity = orderWarehouse.TotalQuantity,
            CheckoutShippingCost = orderWarehouse.CheckoutShippingCost,
            ActualShippingCost = orderWarehouse.ActualShippingCost,
            ShipmentCount = outbound.Count,
            ParcelCount = outbound.Sum(x => x.Parcels.Count),
            Note = orderWarehouse.Note,
            CustomerNote = orderWarehouse.Order?.CustomerNote,
            AllocatedItems = allocatedItems,
            PackedItems = packedItems,
            RemainingItems = remainingItems,
            Shipments = outbound
                .OrderBy(x => x.ShipmentNumber)
                .Select(x => new ShipmentSummaryDto
                {
                    Id = x.Id,
                    Status = x.Status,
                    ShippingMethod =
                        x.FulfillmentShippingMethodName
                        ?? x.CheckoutShippingMethodName,
                    CheckoutShippingCost = x.CheckoutShippingCost,
                    ActualShippingCost = x.ActualShippingRate ?? 0,
                    ParcelCount = x.Parcels.Count,
                    ItemQuantity = x.Parcels
                        .SelectMany(p => p.ParcelItems)
                        .Sum(i => i.Quantity)
                })
                .ToList()
        };
    }

    // =========================================================
    // SHIPMENT
    // =========================================================

    public async Task<List<ShipmentDto>> GetShipmentsAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var orderWarehouse =
            await GetOrderWarehouseForPackingOrThrowAsync(
                orderId,
                warehouseId,
                cancellationToken,
                WarehouseAccess.View);

        return OutboundShipments(orderWarehouse)
            .OrderBy(x => x.ShipmentNumber)
            .Select(MapShipmentToDto)
            .ToList();
    }

    public async Task<ShipmentDto> GetShipmentAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken,
                WarehouseAccess.View);

        var dto = MapShipmentToDto(shipment);
        dto.ScanRequired = await _businessSettings.GetIntAsync(
            BusinessSettingKeys.PackingRequireScanBeforeConfirm, cancellationToken) == 1;
        return dto;
    }

    // Tạo shipment rỗng để đóng gói phần hàng còn lại của order warehouse
    public async Task<ShipmentDto> CreateShipmentAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var orderWarehouse =
            await GetOrderWarehouseForPackingOrThrowAsync(
                orderId,
                warehouseId,
                cancellationToken);

        EnsureOrderReadyForPacking(orderWarehouse.Order);

        var packedQuantities =
            GetPackedQuantities(orderWarehouse, null);

        var hasRemaining = orderWarehouse.Items.Any(x =>
            x.Quantity > packedQuantities.GetValueOrDefault(x.Id));

        if (!hasRemaining)
        {
            throw new BadRequestException(
                "Mọi sản phẩm đã được đóng gói, không cần tạo shipment mới.");
        }

        // Snapshot giá / phương thức lúc checkout lấy từ kiện giao của đơn, không từ kiện đổi / trả
        var shipment = CreateShipmentFrom(
            orderWarehouse,
            OutboundShipments(orderWarehouse).OrderBy(x => x.ShipmentNumber).FirstOrDefault());

        orderWarehouse.Shipments.Add(shipment);

        RecalculateOrderWarehouseSummary(orderWarehouse);

        await RecalculateOrderStatusesAsync(
            orderWarehouse.OrderId,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapShipmentToDto(shipment);
    }

    // Kho chỉ chỉnh thông tin dự kiến (phương thức/hãng vận chuyển) trước khi mua
    // label. Tracking/label/rate thực tế chỉ được ghi qua BuyLabelAsync.
    public async Task<ShipmentDto> UpdateShipmentAsync(
        int shipmentId,
        UpdateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        if (request == null)
        {
            throw new BadRequestException(
                "Dữ liệu cập nhật shipment không được để trống.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsureOrderReadyForPacking(shipment.OrderWarehouse.Order);

        if (shipment.LabelPurchaseStatus.HoldsCarrierLabel())
        {
            throw new BadRequestException(
                "Shipment đã mua label, không thể chỉnh sửa.");
        }

        if (request.TrackingNumber != null ||
            request.LabelUrl != null ||
            request.LabelPurchasedAt != null ||
            request.FulfillmentShippingRate != null ||
            request.FulfillmentCurrency != null ||
            request.ProviderShipmentId != null)
        {
            throw new BadRequestException(
                "Tracking, label và phí ship thực tế chỉ được cập nhật khi mua label.");
        }

        if (request.IsShippingPreferenceOverridden ||
            request.ShippingOverrideReason != null)
        {
            throw new BadRequestException(
                "Chưa hỗ trợ ghi đè shipping preference cho shipment.");
        }

        shipment.FulfillmentShippingMethodName =
            request.FulfillmentShippingMethod;

        shipment.Carrier = request.ShippingProvider;

        shipment.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapShipmentToDto(shipment);
    }

    // Xóa shipment đang đóng gói: hàng trong các parcel quay về "chưa đóng gói"
    public async Task<bool> DeleteShipmentAsync(
        int shipmentId,
        CancellationToken cancellationToken)
    {
        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var orderWarehouse =
            await _packingRepository.GetOrderWarehouseForPackingAsync(
                shipment.OrderWarehouseId,
                cancellationToken)
            ?? throw new NotFoundException(
                "Không tìm thấy thông tin order warehouse.");

        foreach (var parcel in shipment.Parcels.ToList())
        {
            await RemoveParcelAsync(shipment, parcel);
        }

        await RemoveProviderMappingsAsync(shipment.Id, null);

        await _redisService.DeleteAsync(
            RedisKeys.ShipmentManagement(shipment.Id));

        orderWarehouse.Shipments.Remove(shipment);
        _orderWarehouseShipmentRepository.Delete(shipment);

        RecalculateOrderWarehouseSummary(orderWarehouse);

        await RecalculateOrderStatusesAsync(
            orderWarehouse.OrderId,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return true;
    }

    // Chuyển một phần hàng (theo parcel) sang shipment mới; mỗi parcel
    // trong request thành 1 parcel mới của shipment mới
    public async Task<List<ShipmentDto>> SplitShipmentAsync(
        int shipmentId,
        SplitShipmentDto request,
        CancellationToken cancellationToken)
    {
        if (request?.Parcels == null || request.Parcels.Count == 0)
        {
            throw new BadRequestException(
                "Phải chọn ít nhất một parcel để split.");
        }

        var duplicatedParcelIds = request.Parcels
            .GroupBy(x => x.ParcelId)
            .Where(x => x.Count() > 1)
            .Select(x => x.Key)
            .ToList();

        if (duplicatedParcelIds.Count > 0)
        {
            throw new BadRequestException(
                $"Parcel bị gửi trùng: {string.Join(", ", duplicatedParcelIds)}.");
        }

        var shipment =
            await GetShipmentForPackingAsync(
                shipmentId,
                cancellationToken);

        EnsurePackingEditable(shipment);

        var orderWarehouse =
            await _packingRepository.GetOrderWarehouseForPackingAsync(
                shipment.OrderWarehouseId,
                cancellationToken)
            ?? throw new NotFoundException(
                "Không tìm thấy thông tin order warehouse.");

        // Validate toàn bộ trước khi thay đổi entity
        var moves = new List<(Parcel Source, List<(ParcelItem Item, int Quantity)> Items)>();

        foreach (var requestParcel in request.Parcels)
        {
            var sourceParcel = shipment.Parcels
                .FirstOrDefault(x => x.Id == requestParcel.ParcelId)
                ?? throw new BadRequestException(
                    $"Parcel {requestParcel.ParcelId} không thuộc shipment {shipmentId}.");

            var requested = GroupRequestedQuantities(
                requestParcel.Items?
                    .Select(x => (x.ProductVariantId, x.Quantity)));

            moves.Add((
                sourceParcel,
                TakeFromParcel(sourceParcel, requested)));
        }

        var totalItems = shipment.Parcels
            .SelectMany(x => x.ParcelItems)
            .Sum(x => x.Quantity);

        var movedItems = moves
            .SelectMany(x => x.Items)
            .Sum(x => x.Quantity);

        if (movedItems >= totalItems)
        {
            throw new BadRequestException(
                "Không thể chuyển toàn bộ hàng sang shipment mới.");
        }

        var config = await _parcelSystemConfigRepository.GetCurrentAsync();

        var newShipment = CreateShipmentFrom(orderWarehouse, shipment);
        orderWarehouse.Shipments.Add(newShipment);

        foreach (var (sourceParcel, items) in moves)
        {
            var newParcel = CreateEmptyParcel();
            newShipment.Parcels.Add(newParcel);

            MoveItems(items, newParcel);

            await RecalculateParcelSpecAsync(newParcel, config);

            if (sourceParcel.ParcelItems.Any(x => x.Quantity > 0))
            {
                RemoveEmptyItems(sourceParcel);
                await RecalculateParcelSpecAsync(sourceParcel, config);
            }
            else
            {
                await RemoveParcelAsync(shipment, sourceParcel);
            }
        }

        shipment.CheckoutShippingCost = CalculateCheckoutShippingCost(shipment);
        newShipment.CheckoutShippingCost = CalculateCheckoutShippingCost(newShipment);

        shipment.UpdatedAt = DateTime.UtcNow;

        RecalculateOrderWarehouseSummary(orderWarehouse);

        await RecalculateOrderStatusesAsync(
            orderWarehouse.OrderId,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return
        [
            MapShipmentToDto(shipment),
            MapShipmentToDto(newShipment)
        ];
    }

    // =========================================================
    // HELPERS
    // =========================================================

    // OrderWarehouse đầy đủ (Items, Shipments, Parcels, ParcelItems), có tracking
    // access: View cho thao tác chỉ đọc, Operate (mặc định) cho vận hành kho (D2)
    private async Task<OrderWarehouse> GetOrderWarehouseForPackingOrThrowAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken,
        WarehouseAccess access = WarehouseAccess.Operate)
    {
        var orderWarehouse =
            await GetOrderWarehouseOrThrowAsync(
                orderId,
                warehouseId,
                cancellationToken,
                access);

        return await _packingRepository.GetOrderWarehouseForPackingAsync(
                orderWarehouse.Id,
                cancellationToken)
            ?? throw new NotFoundException(
                "Không tìm thấy thông tin order warehouse.");
    }

    private static List<OrderWarehouseShipment> OutboundShipments(OrderWarehouse orderWarehouse) =>
        orderWarehouse.Shipments.Where(x => x.AftersaleId == null).ToList();

    // Shipment mới copy snapshot shipping lúc checkout từ shipment nguồn
    private static OrderWarehouseShipment CreateShipmentFrom(
        OrderWarehouse orderWarehouse,
        OrderWarehouseShipment? source)
    {
        var nextNumber = orderWarehouse.Shipments.Count == 0
            ? 1
            : orderWarehouse.Shipments.Max(x => x.ShipmentNumber) + 1;

        return new OrderWarehouseShipment
        {
            OrderWarehouseId = orderWarehouse.Id,
            ShipmentNumber = nextNumber,
            ShippingType = ShippingType.DeliveryShipment,
            Status = OrderWarehouseShipmentStatus.Packing,
            ShipmentPackingStatus = ShipmentPackingStatus.Packing,
            LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
            CheckoutShippingCost = 0,
            CheckoutShippingMethod = source?.CheckoutShippingMethod,
            CheckoutShippingMethodName = source?.CheckoutShippingMethodName,
            CheckoutCarrier = source?.CheckoutCarrier,
            CheckoutService = source?.CheckoutService,
            CheckoutDeliveryDays = source?.CheckoutDeliveryDays,
            CheckoutShippingCurrency = source?.CheckoutShippingCurrency,
            CheckoutDeliveryDateGuaranteed = source?.CheckoutDeliveryDateGuaranteed,
            IsManuallyAdjusted = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    private static OrderWarehouseItemDto MapOrderWarehouseItem(
        OrderWarehouseItem item,
        int quantity)
    {
        return new OrderWarehouseItemDto
        {
            Id = item.Id,
            OrderItemId = item.OrderItemId,
            ProductVariantId = item.ProductVariantId,
            Quantity = quantity,
            Type = item.Type,
            ParentOrderWarehouseItemId = item.ParentOrderWarehouseItemId,
            CustomerNote = item.OrderItem?.CustomerNote,
            AddOns = PackingAddOnDto.From(item.OrderItem)
        };
    }
}
