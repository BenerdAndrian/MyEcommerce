using es;
using Microsoft.Extensions.Options;

public interface IOrderItemLifecycleService
{
    // Tracking: item đã giao đủ -> Delivered + hạn after-sale (snapshot từ BusinessSetting
    // "AfterSales.RequestWindowDays" lúc giao). Order phải load kèm parcel item.
    // Không SaveChanges (chạy trong transaction tracking của caller).
    // deliveredAt = giờ hãng báo giao (webhook): hạn after-sale tính từ đó, không từ lúc xử lý; null = bây giờ
    Task MarkDeliveredItemsAsync(Order order, DateTime? deliveredAt = null);

    // Khách xác nhận đã nhận và hài lòng với 1 item (tự mở transaction)
    Task ConfirmReceiptAsync(int orderId, int orderItemId);

    // Khách xác nhận đã nhận cả đơn: Delivered -> CustomerReceived, xác nhận các item đã giao
    // không có after-sale mở, rồi Completed nếu mọi item đã chốt. Idempotent (tự mở transaction).
    Task<OrderFulfillmentStatus> ConfirmOrderReceivedAsync(int orderId);

    // Kiểm tra item còn được yêu cầu trả/đổi không (gọi khi tạo after-sale)
    void EnsureAfterSalesAllowed(OrderItem orderItem);

    // After-sale thay đổi (từ chối, hủy, kiểm định xong...): tự xác nhận item đã quá hạn
    // và chốt lượt promotion. Chạy trong transaction của caller.
    Task OnAfterSaleChangedAsync(int orderId, string reason);

    // Return đạt kiểm định: cộng số lượng đã trả rồi chốt. Chạy trong transaction của caller.
    Task RecordReturnAsync(int orderId, int orderItemId, int quantity, string reason);

    // Worker: order có item hết hạn cần tự xác nhận hoặc còn lượt promotion đang giữ chỗ
    Task<List<int>> GetDueOrderIdsAsync();

    // Worker: tự xác nhận item hết hạn + chốt lượt promotion của 1 order (tự mở transaction).
    // Worker gọi mỗi order trong 1 scope riêng để lỗi của order này không lẫn sang order khác.
    Task FinalizeDueOrderAsync(int orderId, CancellationToken cancellationToken);
}

public class OrderItemLifecycleService : IOrderItemLifecycleService
{
    private const int BatchSize = 200;

    private readonly IOrderRepository _orderRepository;
    private readonly IAfterSalesRepository _afterSalesRepository;
    private readonly IPromotionUsageRepository _promotionUsageRepository;
    private readonly IPromotionUsageService _promotionUsageService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly IBusinessSettingsService _businessSettings;

    public OrderItemLifecycleService(
        IOrderRepository orderRepository,
        IAfterSalesRepository afterSalesRepository,
        IPromotionUsageRepository promotionUsageRepository,
        IPromotionUsageService promotionUsageService,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IBusinessSettingsService businessSettings)
    {
        _orderRepository = orderRepository;
        _afterSalesRepository = afterSalesRepository;
        _promotionUsageRepository = promotionUsageRepository;
        _promotionUsageService = promotionUsageService;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _businessSettings = businessSettings;
    }

    public async Task MarkDeliveredItemsAsync(Order order, DateTime? deliveredAt = null)
    {
        var now = deliveredAt ?? Now();
        var windowDays = await _businessSettings.GetIntAsync(SalesChannelRules.AfterSalesRequestWindowKey(order.SalesChannel));

        var parcelItems = order.OrderWarehouses
            .SelectMany(x => x.Shipments)
            // Hàng đổi/gửi trả lại (after-sale) giao tới không làm item gốc thành "đã giao"
            .Where(x => x.ShippingType == ShippingType.DeliveryShipment && x.AftersaleId == null)
            .SelectMany(x => x.Parcels)
            .SelectMany(parcel => parcel.ParcelItems.Select(item => (
                item.OrderItemId,
                item.Quantity,
                Delivered: parcel.Status == ParcelStatus.Delivered)))
            .ToList();

        foreach (var item in order.OrderItems)
        {
            if (item.ReceiptStatus == OrderItemReceiptStatus.AwaitingDelivery &&
                OrderItemLifecycleRules.IsFullyDelivered(item, parcelItems))
            {
                OrderItemLifecycleRules.MarkDelivered(item, now, windowDays);
            }
        }
    }

    public async Task ConfirmReceiptAsync(int orderId, int orderItemId)
    {
        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != _currentUserService.UserId)
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");

        var item =
            order.OrderItems.FirstOrDefault(x => x.Id == orderItemId)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm trong đơn hàng.");

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            var openIds = await _afterSalesRepository.GetOpenAfterSaleOrderItemIdsAsync(orderId);

            OrderItemLifecycleRules.ConfirmReceipt(item, Now(), openIds.Contains(item.Id));

            await _promotionUsageService.SettleAsync(order, openIds, "Khách xác nhận đã nhận hàng");

            OrderCompletionRules.TryComplete(order, openIds, Now());

            order.UpdatedAt = Now();

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task<OrderFulfillmentStatus> ConfirmOrderReceivedAsync(int orderId)
    {
        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != _currentUserService.UserId)
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            var now = Now();

            if (OrderCompletionRules.MarkCustomerReceived(order, now))
            {
                var openIds = await _afterSalesRepository.GetOpenAfterSaleOrderItemIdsAsync(orderId);

                // Item đang có after-sale mở giữ nguyên để return/exchange hợp lệ chạy tiếp
                foreach (var item in order.OrderItems.Where(x =>
                    x.ReceiptStatus == OrderItemReceiptStatus.Delivered &&
                    !openIds.Contains(x.Id)))
                {
                    OrderItemLifecycleRules.ConfirmReceipt(item, now, hasOpenAfterSale: false);
                }

                await _promotionUsageService.SettleAsync(order, openIds, "Khách xác nhận đã nhận đơn hàng");

                OrderCompletionRules.TryComplete(order, openIds, now);

                order.UpdatedAt = now;
                await _unitOfWork.SaveChangesAsync();
            }

            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return order.OrderFulfillmentStatus;
    }

    public void EnsureAfterSalesAllowed(OrderItem orderItem)
    {
        OrderItemLifecycleRules.EnsureAfterSalesAllowed(orderItem, Now());
    }

    public async Task OnAfterSaleChangedAsync(int orderId, string reason)
    {
        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        await FinalizeOrderAsync(order, reason);
    }

    public async Task RecordReturnAsync(int orderId, int orderItemId, int quantity, string reason)
    {
        var order =
            await _orderRepository.GetWithFulfillmentAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        var item =
            order.OrderItems.FirstOrDefault(x => x.Id == orderItemId)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm trong đơn hàng.");

        OrderItemLifecycleRules.RecordReturn(item, quantity);

        await FinalizeOrderAsync(order, reason);
    }

    public async Task<List<int>> GetDueOrderIdsAsync()
    {
        return (await _orderRepository.GetOrderIdsWithDueReceiptItemsAsync(Now(), BatchSize))
            .Concat(await _promotionUsageRepository.GetOrderIdsWithReservedUsageAsync(BatchSize))
            .Distinct()
            .ToList();
    }

    public async Task FinalizeDueOrderAsync(int orderId, CancellationToken cancellationToken)
    {
        await _unitOfWork.BeginTransactionAsync();

        try
        {
            var order = await _orderRepository.GetWithFulfillmentAsync(orderId);

            if (order != null)
            {
                await FinalizeOrderAsync(order, "Hết hạn after-sale");
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Tự xác nhận item quá hạn (không còn after-sale mở) rồi chốt lượt promotion
    private async Task FinalizeOrderAsync(Order order, string reason)
    {
        if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled)
            return;

        var now = Now();
        var openIds = await _afterSalesRepository.GetOpenAfterSaleOrderItemIdsAsync(order.Id);

        var changed = false;

        foreach (var item in order.OrderItems)
        {
            changed |= OrderItemLifecycleRules.TryAutoConfirm(item, now, openIds.Contains(item.Id));
        }

        await _promotionUsageService.SettleAsync(order, openIds, reason);

        changed |= OrderCompletionRules.TryComplete(order, openIds, now);

        if (changed)
            order.UpdatedAt = now;
    }

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;
}
