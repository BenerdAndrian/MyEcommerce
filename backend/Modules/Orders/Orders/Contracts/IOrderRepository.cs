using es;

public interface IOrderRepository : IBaseRepository<Order>
{
    // Khóa order + shipment trong transaction của caller rồi đọc lại trạng thái mới nhất; null = không có order
    Task<OrderLockState?> LockOrderForUpdateAsync(int orderId, CancellationToken cancellationToken = default);

    Task<List<Order>> GetOrdersByPromotionId(int promotionId);
    Task <List<Order>> GetOrdersByUserIdAsync(int userId);
    Task<List<Order>> GetAllOrdersAsync();
    Task<PagedResult<Order>> QueryOrdersAsync(OrderQueryDto request);
    // userId = null: mọi đơn (Admin); có giá trị: chỉ đơn của user đó (khách)
    Task<Order?> GetOrderDetailAsync(int orderId, int? userId);
    //
    Task<Order?> GetByIdWithItemsAsync(int orderId);
    // Order kèm OrderItems, OrderWarehouses(+Items, Shipments, Parcels), có tracking
    Task<Order?> GetWithFulfillmentAsync(int orderId);
    // Promotion/voucher/coupon đã áp dụng cho order
    Task<List<OrderPromotion>> GetOrderPromotionsAsync(int orderId);
    Task AddOrderPromotionAsync(OrderPromotion orderPromotion);
    Task<bool> HasUserHasPurchasedProduct(int userId, int productId);

    Task<List<Order>> GetOrdersByCouponIdAsync(int couponId);

    Task<List<Order>> GetVoucherOrdersByVoucherIdAsync(int voucherId);

    // Xóa toàn bộ OrderWarehouse/Shipment/Parcel/provider mapping của order (đổi địa chỉ trước
    // khi xác nhận). Caller SaveChanges trong transaction.
    Task RemoveFulfillmentAsync(int orderId);

    // Đơn chờ xác nhận, thanh toán online chưa trả, đặt trước cutoff (worker hủy đơn quá hạn)
    Task<List<int>> GetUnpaidOnlineOrderIdsExpiredAsync(DateTime now, DateTime legacyCreatedBefore, int take);

    // Order có item đã giao, hết hạn after-sale mà chưa xác nhận (worker tự xác nhận)
    Task<List<int>> GetOrderIdsWithDueReceiptItemsAsync(DateTime now, int take);
}
