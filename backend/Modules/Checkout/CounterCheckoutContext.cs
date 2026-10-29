// s15v O3-2 (design/store-fulfilment.md §10.1): quầy "đặt hộ" khách một đơn giao tới nhà bằng ĐÚNG pipeline checkout + đặt đơn online
// (phân bổ kho, báo giá ship, chia phí ship, PromotionEngine, quà / add-on / điểm). Context theo request (scoped): khách là ai, ở cửa hàng /
// ca nào. Chỉ module POS gọi Begin, SAU khi kiểm quyền nhân viên cửa hàng + khách tồn tại; client không đặt được (không có endpoint nào nhận
// customerUserId rồi đi thẳng vào checkout). Không Begin → mọi thứ như cũ (khách = người đăng nhập).
public sealed class CounterCheckoutContext
{
    public int? CustomerUserId { get; private set; }
    public int? StoreId { get; private set; }
    public int? ShiftId { get; private set; }
    // Phương thức thu tại quầy (tiền mặt / chuyển khoản) dùng khi đặt đơn thay cho phương thức online của phiên
    public int? PaymentMethodId { get; private set; }
    public bool IsCounter => CustomerUserId != null;

    public void UsePayment(int paymentMethodId)
    {
        if (!IsCounter)
            throw new InvalidOperationException("Chỉ quầy mới thu tiền khi đặt hộ.");
        PaymentMethodId = paymentMethodId;
    }

    public void Begin(int customerUserId, int storeId, int shiftId)
    {
        if (IsCounter && (CustomerUserId != customerUserId || StoreId != storeId || ShiftId != shiftId))
            throw new InvalidOperationException("Một request chỉ đặt hộ một khách tại một ca.");
        (CustomerUserId, StoreId, ShiftId) = (customerUserId, storeId, shiftId);
    }

    // Khách của checkout: đặt hộ tại quầy → khách đó; còn lại → người đăng nhập
    public int CustomerOr(int currentUserId) => CustomerUserId ?? currentUserId;

    // Phiên tạo tại quầy chỉ dùng tại quầy của đúng cửa hàng; phiên khách tự tạo chỉ khách tự dùng
    public bool Owns(CheckoutSession session) => session.CounterStoreId == StoreId;
}
