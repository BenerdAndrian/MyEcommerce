public class ShipmentTrackingService
    : IShipmentTrackingService
{
    private readonly IOrderWarehouseShipmentRepository
        _shipmentRepository;

    private readonly IShipmentTrackingEventsRepository
        _shippingTrackingEventsRepository;

    private readonly IOrderRepository _orderRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOrderWarehouseShipmentParcelProviderRepository _parcelProviderRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IOrderLineStock _lineStock;
    private readonly IFulfillmentService _fulfillmentService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IOrderItemLifecycleService _orderItemLifecycleService;
    private readonly IAfterSalesRepository _afterSalesRepository;

    private readonly IEnumerable<ICarrierTrackingTarget> _otherTargets;
    private readonly IDomainEventOutbox _outbox;

    public ShipmentTrackingService(
        IOrderWarehouseShipmentRepository shipmentRepository,
        IShipmentTrackingEventsRepository shippingTrackingEventsRepository,
        IOrderRepository orderRepository,
        ICurrentUserService currentUserService,
        IOrderWarehouseShipmentParcelProviderRepository parcelProviderRepository,
        IInventoryService inventoryService,
        IOrderLineStock lineStock,
        IFulfillmentService fulfillmentService,
        IUnitOfWork unitOfWork,
        IOrderItemLifecycleService orderItemLifecycleService,
        IAfterSalesRepository afterSalesRepository,
        IEnumerable<ICarrierTrackingTarget> otherTargets,
        IDomainEventOutbox outbox)
    {
        _otherTargets = otherTargets;
        _outbox = outbox;
        _orderItemLifecycleService = orderItemLifecycleService;
        _afterSalesRepository = afterSalesRepository;
        _parcelProviderRepository = parcelProviderRepository;
        _inventoryService = inventoryService;
        _lineStock = lineStock;
        _fulfillmentService = fulfillmentService;
        _unitOfWork = unitOfWork;

        _shipmentRepository =
            shipmentRepository;

        _shippingTrackingEventsRepository =
            shippingTrackingEventsRepository;

        _orderRepository = orderRepository;
        _currentUserService = currentUserService;
    }

    public async Task<List<ShipmentTrackingEvent>>
        GetAllShippingTrackingEventsAsync(
            int shipmentId)
    {
        var shipment =
            await _shipmentRepository
                .GetByIdAsync(shipmentId);

        if (shipment == null)
        {
            throw new NotFoundException(
                "Không tìm thấy shipment.");
        }

        return await _shippingTrackingEventsRepository
            .GetByOrderWarehouseShipmentIdAsync(shipmentId);
    }

    public async Task<List<ShipmentTrackingEvent>>
        GetOrderTrackingEventsAsync(
            int orderId)
    {
        var order =
            await _orderRepository.GetByIdAsync(orderId);

        if (order == null)
        {
            throw new NotFoundException(
                "Không tìm thấy đơn hàng.");
        }

        // Admin xem mọi đơn; còn lại chỉ đơn của mình
        if (!_currentUserService.IsInRole("Admin") &&
            order.UserID != _currentUserService.UserId)
        {
            throw new ForbiddenException(
                "Bạn không có quyền xem đơn hàng này.");
        }

        var events = await _shippingTrackingEventsRepository
            .GetByOrderIdAsync(orderId);

        // Dòng sự cố của hãng (mất / hỏng) chỉ nhân viên xem
        return _currentUserService.IsInRole("Admin")
            ? events
            : events.Where(CarrierTimelineRules.VisibleToCustomer).ToList();
    }

    // Dòng hành trình không đổi trạng thái kiện (CarrierTimelineRules). Sự cố → sự kiện báo Admin + kho (cùng lần lưu, outbox).
    private async Task RecordTimelineOnlyAsync(Parcel parcel, CarrierTrackingUpdate update, ParcelStatus? mapped, CancellationToken cancellationToken)
    {
        if (!CarrierTimelineRules.ShouldRecord(parcel.Status, update.Status, mapped))
            return;

        var shipment = parcel.OrderWarehouseShipment;
        var latest = await _shippingTrackingEventsRepository.GetLatestAsync(shipment.Id, update.TrackingCode);

        if (CarrierTimelineRules.IsRepeat(latest, update.Status, update.Description))
            return;

        await _shippingTrackingEventsRepository.AddAsync(new ShipmentTrackingEvent
        {
            OrderWarehouseShipmentId = shipment.Id,
            status = update.Status,
            Description = update.Description,
            OccuredAt = update.EffectiveAt(DateTime.UtcNow),
            TrackingCode = update.TrackingCode
        });

        _outbox.Add(new ShipmentTrackingRecorded(shipment.OrderWarehouse.OrderId, shipment.Id, shipment.OrderWarehouse.WarehouseId));
        if (update.Status == ShipmentStatus.Exception)
            _outbox.Add(new CarrierExceptionReported(shipment.OrderWarehouse.OrderId, shipment.Id, shipment.OrderWarehouse.WarehouseId,
                update.TrackingCode, update.Description));

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // =========================================================
    // CARRIER TRACKING UPDATE
    // =========================================================
    //
    // Parcel chỉ đi tới (event cũ/gửi lại bị bỏ qua). Lần đầu parcel rời kho
    // (LabelPurchased -> đang giao/đã giao/...) thì chuyển tồn kho giữ chỗ
    // thành đã bán cho các item trong parcel.

    public async Task<bool> ApplyCarrierTrackingUpdateAsync(
        CarrierTrackingUpdate update,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(update.TrackingCode))
            return false;

        var newStatus = MapToParcelStatus(update.Status);

        var parcelProvider =
            await _parcelProviderRepository.GetByTrackingNumberAsync(
                update.TrackingCode);

        // s15v: mã vận đơn không thuộc kiện của đơn / after-sale → đích tracking khác (vận đơn điều chuyển kho, …)
        if (parcelProvider?.Parcel == null)
        {
            foreach (var target in _otherTargets)
                if (await target.TryApplyAsync(update, cancellationToken))
                    return true;
            return false;
        }

        var parcel = parcelProvider.Parcel;
        var shipment = parcel.OrderWarehouseShipment;

        // Không đổi trạng thái kiện: chỉ ghi hành trình (đang tới lấy / chặng con / sự cố) rồi trả false
        if (newStatus == null || !CanMoveTo(parcel.Status, newStatus.Value))
        {
            await RecordTimelineOnlyAsync(parcel, update, newStatus, cancellationToken);
            return false;
        }

        var leavesWarehouse =
            parcel.Status == ParcelStatus.LabelPurchased;

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            if (leavesWarehouse && shipment.ShippingType == ShippingType.ReturnShipment)
            {
                // Hàng trả rời tay khách: không đụng tồn kho (hàng chưa về kho, chưa kiểm định),
                // chỉ ghi nhận đã bàn giao theo giờ sự kiện của carrier
                if (shipment.AftersaleId.HasValue)
                {
                    var afterSale = await _afterSalesRepository.GetByIdAsync(shipment.AftersaleId.Value);

                    if (afterSale != null)
                        AfterSaleDeadlineRules.MarkHandedOver(afterSale, update.OccurredAt);
                }
            }
            else if (leavesWarehouse && shipment.AfterSalePurpose != AfterSaleShipmentPurpose.SendBack)
            {
                // Hàng giao của đơn và hàng đổi (đã giữ tồn lúc phân bổ) thành đã bán. Hàng gửi trả lại
                // (không đạt kiểm định) không nằm trong tồn bán được nên không đụng tồn kho.
                foreach (var item in parcel.ParcelItems)
                    await _lineStock.SellAsync(item.OrderItemId, item.ProductVariantId, shipment.OrderWarehouse.WarehouseId, item.Quantity,
                        shipment.OrderWarehouse.OrderId);
            }

            parcel.Status = newStatus.Value;
            shipment.UpdatedAt = DateTime.UtcNow;

            await _shippingTrackingEventsRepository.AddAsync(new ShipmentTrackingEvent
            {
                OrderWarehouseShipmentId = shipment.Id,
                status = update.Status,
                Description = update.Description,
                OccuredAt = update.OccurredAt,
                TrackingCode = update.TrackingCode
            });
            _outbox.Add(new ShipmentTrackingRecorded(shipment.OrderWarehouse.OrderId, shipment.Id, shipment.OrderWarehouse.WarehouseId));

            var order =
                await _orderRepository.GetWithFulfillmentAsync(
                    shipment.OrderWarehouse.OrderId)
                ?? throw new NotFoundException("Không tìm thấy order của parcel.");

            // Mốc giao theo giờ hãng (callback có thể tới trễ hàng giờ khi app tắt / GHN gửi lại)
            var eventAt = update.EffectiveAt(DateTime.UtcNow);

            await _fulfillmentService.RecalculateStatuses(order, eventAt);

            // Hàng đổi / hàng gửi trả lại đã giao hết tới khách → after-sale hoàn tất
            if (shipment.AftersaleId is { } afterSaleId &&
                shipment.AfterSalePurpose is AfterSaleShipmentPurpose.Replacement or AfterSaleShipmentPurpose.SendBack)
            {
                var deliveries = order.OrderWarehouses
                    .SelectMany(x => x.Shipments)
                    .Where(x => x.AftersaleId == afterSaleId &&
                                x.AfterSalePurpose == shipment.AfterSalePurpose)
                    .ToList();

                if (deliveries.Count > 0 && deliveries.All(x => x.Status == OrderWarehouseShipmentStatus.Delivered))
                {
                    var afterSale = await _afterSalesRepository.GetByIdAsync(afterSaleId);

                    if (afterSale != null && afterSale.AfterSaleRequestStatus != AfterSaleRequestStatus.Completed)
                        AfterSaleLogisticsService.Complete(afterSale, update.OccurredAt);
                }
            }

            // Item giao đủ -> bắt đầu hạn after-sale 5 ngày (decision 8)
            await _orderItemLifecycleService.MarkDeliveredItemsAsync(order, eventAt);

            order.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await _unitOfWork.CommitTransactionAsync();

            return true;
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    private static ParcelStatus? MapToParcelStatus(ShipmentStatus status)
    {
        return status switch
        {
            ShipmentStatus.PickedUp or ShipmentStatus.InTransit => ParcelStatus.InTransit,
            ShipmentStatus.OutForDelivery => ParcelStatus.OutForDelivery,
            ShipmentStatus.Delivered => ParcelStatus.Delivered,
            ShipmentStatus.DeliveryFailed => ParcelStatus.DeliveryFailed,
            ShipmentStatus.Returned => ParcelStatus.Returned,
            // Label bị hủy do hệ thống tự void; các trạng thái trước khi lấy hàng không đổi parcel
            _ => null
        };
    }

    // Chỉ parcel đã mua label mới nhận tracking; trạng thái chỉ đi tới,
    // riêng DeliveryFailed được giao lại (InTransit/OutForDelivery/Delivered) hoặc hoàn
    internal static bool CanMoveTo(ParcelStatus current, ParcelStatus next)
    {
        if (current is ParcelStatus.Packing
            or ParcelStatus.PackingConfirmed
            or ParcelStatus.Cancelled
            or ParcelStatus.Returned)
        {
            return false;
        }

        if (current == ParcelStatus.DeliveryFailed)
        {
            return next is ParcelStatus.InTransit
                or ParcelStatus.OutForDelivery
                or ParcelStatus.Delivered
                or ParcelStatus.Returned;
        }

        return Rank(next) > Rank(current);
    }

    private static int Rank(ParcelStatus status)
    {
        return status switch
        {
            ParcelStatus.LabelPurchased => 1,
            ParcelStatus.InTransit => 2,
            ParcelStatus.OutForDelivery => 3,
            ParcelStatus.DeliveryFailed => 3,
            ParcelStatus.Delivered => 4,
            ParcelStatus.Returned => 5,
            _ => 0
        };
    }
}
