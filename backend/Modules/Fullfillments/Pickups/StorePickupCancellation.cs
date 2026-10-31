using es;

// s15v CC1d (design/store-fulfilment.md §9, CC3): đơn nhận tại cửa hàng khách không tới lấy (hết hạn giữ) hoặc cửa hàng hủy
// (StoreManager, có lý do) → hủy đơn bằng đúng lõi hủy của đơn (nhả hàng giữ, trả lượt khuyến mại, trạng thái mọi cấp), rồi:
// đã trả → nghĩa vụ hoàn đủ trong sổ hoàn (Admin hoàn ở cổng rồi chốt); trả khi nhận chưa thu → payment Failed (như hết hạn
// thanh toán). Lõi không biết phiếu / cửa hàng: module Stores gọi trong transaction đã giành phiếu (caller SaveChanges).
public interface IStorePickupCancellation
{
    // true = đã ghi nghĩa vụ hoàn tiền (đơn đã trả)
    Task<bool> CancelUncollectedAsync(int orderId, CancellationToken ct = default);
}

public sealed class StorePickupCancellation(
    IOrderRepository orders,
    IOrderService orderService,
    IPaymentRepository payments,
    IPaymentTransactionRepository transactions,
    IPaymentRefundService refunds,
    OrderAuditContext audit) : IStorePickupCancellation
{
    public async Task<bool> CancelUncollectedAsync(int orderId, CancellationToken ct = default)
    {
        var order = await orders.GetWithFulfillmentAsync(orderId) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        if (order.FulfilmentMethod != FulfilmentMethod.StorePickup)
            throw new BadRequestException("Đơn này không phải đơn nhận tại cửa hàng.");
        if (order.OrderFulfillmentStatus is OrderFulfillmentStatus.Delivered or OrderFulfillmentStatus.CustomerReceived or OrderFulfillmentStatus.Completed)
            throw new ConflictException("Khách đã nhận hàng, không hủy được.");

        var payment = await payments.GetPaymentByOrderId(orderId) ?? throw new NotFoundException("Không tìm thấy khoản thanh toán của đơn.");
        // Lõi hủy khóa dòng đơn + kiểm lại đã hủy chưa → hủy lặp / cùng lúc với yêu cầu hủy của khách: 409, không nhả hàng hai lần
        audit.Use("Quá hạn nhận tại cửa hàng (khách không đến nhận)");
        await orderService.DeleteOrderByOrderEntityAsync(order);

        if (payment.PaymentStatus == PaymentStatus.Paid)
            return await refunds.AddOrderCancelledAsync(payment, order);

        if (payment.PaymentStatus == PaymentStatus.Pending)
        {
            payment.PaymentStatus = PaymentStatus.Failed;
            order.PaymentStatus = PaymentStatus.Failed;
            foreach (var transaction in await transactions.GetAllPaymentTransactionByPaymentIdAsync(payment.Id))
                if (transaction.PaymentStatus == PaymentStatus.Pending)
                    transaction.PaymentStatus = PaymentStatus.Failed;
        }
        return false;
    }
}
