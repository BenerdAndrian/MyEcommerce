// POS O4 (user 2026-10-27): đơn tại quầy có thể không gắn tài khoản (khách vãng lai, Order.UserID = null).
// Luồng chỉ có ở đơn có khách (voucher / coupon theo user, packing đơn online) lấy id qua đây: một chỗ báo lỗi rõ ràng
// thay vì mỗi nơi tự ép kiểu.
public static class OrderCustomer
{
    public static int RequireUserId(es.Order order) =>
        order.UserID ?? throw new BadRequestException($"Đơn hàng #{order.Id} không gắn tài khoản khách hàng.");
}
