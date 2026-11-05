using es;

public interface IOrderService
{
    // Đặt hàng từ checkout session (Redis) của user hiện tại
    Task<PlaceOrderResultDto> PlaceOrderAsync(string checkoutSessionId);

    Task<PagedResult<OrderResponseDto>> GetOrdersAsync(OrderQueryDto request);
    Task<OrderDetailDto> GetMyOrderDetailAsync(int orderId);
    // Admin: chi tiết đơn bất kỳ (GET api/admin/orders/{orderId})
    Task<OrderDetailDto> GetOrderDetailAsync(int orderId);
    Task<List<OrderResponseDto>> GetMyOrdersAsync();
    Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId);

    Task UpdateOrderByIdAsync(int orderId, UpdateOrderDto dto);

    // s15r: khách sửa ghi chú đơn / dòng hàng khi đơn còn chờ xác nhận (OrderNoteRules)
    Task<OrderDetailDto> UpdateMyOrderNotesAsync(int orderId, UpdateOrderNotesRequest request);

    // Khách đổi địa chỉ giao (địa chỉ đã lưu của mình) khi admin chưa xác nhận đơn:
    // phân bổ kho, shipment, phí ship và tổng tiền được tính lại phía server
    Task<PlaceOrderResultDto> ChangeShippingAddressAsync(int orderId, int userAddressId);

    // Worker: đơn online quá hạn chưa thanh toán (UnpaidOrderOptions)
    Task<List<int>> GetExpirableUnpaidOrderIdsAsync();

    // Hủy đơn online quá hạn (kiểm tra lại điều kiện trong transaction). false = không còn đủ điều kiện.
    Task<bool> ExpireUnpaidOrderAsync(int orderId, CancellationToken cancellationToken = default);
    // Luật 65: Admin đóng tay khoản kẹt là "chưa thanh toán" → hủy như hết hạn, không hỏi cổng; false = đơn không còn đủ điều kiện
    Task<bool> CloseUnpaidOrderAsNotPaidAsync(int orderId, string reason, CancellationToken cancellationToken = default);

    // Trạng thái fulfillment (Packing → … → Delivered) do OrderFulfillmentStatusCalculator
    // tính từ OrderWarehouse; admin chỉ xác nhận đơn.
    Task ConfirmOrderAsync(int orderId);

    Task DeleteOrderByIdAsync(int orderId);
    Task DeleteOrderByOrderEntityAsync(Order order);
    Task DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId);
    Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity);
}
