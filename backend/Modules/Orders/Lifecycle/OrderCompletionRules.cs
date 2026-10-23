using es;

// Vòng đời cuối của đơn (policy đã chốt 2026-10-14):
//   Delivered        = carrier xác nhận giao xong mọi warehouse (OrderFulfillmentStatusCalculator)
//   CustomerReceived = khách chủ động bấm "đã nhận hàng"
//   Completed        = trạng thái cuối: mọi item (trừ quà tặng) đã chốt, tức khách xác nhận,
//                      tự xác nhận khi hết hạn trả hàng (decision 8) hoặc đã trả hết, và không
//                      còn after-sale đang mở.
// Webhook carrier không bao giờ tự đưa đơn tới Completed. After-sale đang mở giữ đơn ở
// Delivered/CustomerReceived để return hợp lệ không bị đóng giữa chừng.
public static class OrderCompletionRules
{
    // Các trạng thái mà đơn có thể hoàn tất (trả một phần vẫn hoàn tất được khi item đã chốt)
    private static bool CanComplete(OrderFulfillmentStatus status) =>
        status is OrderFulfillmentStatus.Delivered
            or OrderFulfillmentStatus.CustomerReceived
            or OrderFulfillmentStatus.PartiallyReturned;

    // Sau khi calculator tính lại từ warehouse: không để webhook lặp/trễ làm lùi trạng thái
    // do khách hoặc lifecycle đã quyết định (CustomerReceived/Completed)
    public static OrderFulfillmentStatus ResolveRecalculated(
        Order order,
        OrderFulfillmentStatus computed,
        DateTime now)
    {
        if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Completed &&
            CanComplete(computed))
        {
            return OrderFulfillmentStatus.Completed;
        }

        if (computed == OrderFulfillmentStatus.Delivered)
        {
            order.DeliveredAt ??= now;

            return order.CustomerReceivedAt.HasValue
                ? OrderFulfillmentStatus.CustomerReceived
                : OrderFulfillmentStatus.Delivered;
        }

        return computed;
    }

    // Khách xác nhận đã nhận cả đơn. Gửi lại khi đã xác nhận/hoàn tất: không lỗi, không đổi gì.
    // Trả về false khi request lặp lại.
    public static bool MarkCustomerReceived(Order order, DateTime now)
    {
        switch (order.OrderFulfillmentStatus)
        {
            case OrderFulfillmentStatus.CustomerReceived:
            case OrderFulfillmentStatus.Completed:
                return false;

            case OrderFulfillmentStatus.Delivered:
            case OrderFulfillmentStatus.PartiallyReturned when order.DeliveredAt.HasValue:
                order.CustomerReceivedAt ??= now;

                if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Delivered)
                    order.OrderFulfillmentStatus = OrderFulfillmentStatus.CustomerReceived;

                return true;

            default:
                throw new BadRequestException(
                    "Đơn hàng chưa được giao xong, chưa thể xác nhận đã nhận hàng.");
        }
    }

    // Hoàn tất khi mọi item thường đã chốt. Trả về true khi vừa chuyển sang Completed.
    public static bool TryComplete(Order order, ISet<int> orderItemIdsWithOpenAfterSale, DateTime now)
    {
        if (!CanComplete(order.OrderFulfillmentStatus))
            return false;

        var items = order.OrderItems.Where(x => !x.IsFreeLine).ToList();

        if (items.Count == 0 ||
            items.Any(x => !OrderItemLifecycleRules.IsFinal(
                x,
                orderItemIdsWithOpenAfterSale.Contains(x.Id))))
        {
            return false;
        }

        order.OrderFulfillmentStatus = OrderFulfillmentStatus.Completed;
        order.CompletedAt ??= now;
        return true;
    }

    // Đánh giá/bình luận sản phẩm: chỉ khi đơn Completed và item chưa bị trả hết
    public static bool CanReview(Order order, OrderItem item) =>
        order.OrderFulfillmentStatus == OrderFulfillmentStatus.Completed &&
        !item.IsFreeLine &&
        item.ReturnedQuantity < item.Quantity;
}
