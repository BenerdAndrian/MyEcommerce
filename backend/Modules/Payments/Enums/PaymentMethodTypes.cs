using es;

public enum PaymentMethodType
{
    Cod = 1,
    Online = 2,
    // Chuyển khoản tại quầy (POS, xác nhận tay bởi StoreManager; P2 sau này: webhook ngân hàng)
    BankTransfer = 3,
    // Tiền mặt tại quầy (POS)
    Cash = 4,
    // s15v: đổi hàng tại quầy — giá trị hàng trả bù thẳng vào đơn mới (không có tiền đi qua). Không bao giờ chọn được khi bán
    ExchangeCredit = 5,
    // s15v CC1a (CC2 b): đơn online nhận tại cửa hàng, khách trả tại quầy lúc nhận hàng
    PayAtStore = 6,
    // DineIn 2e-2: phần cọc đặt bàn trừ vào hóa đơn bàn (hệ thống tự tạo, không chọn được khi bán; tiền thật nằm ở đơn cọc)
    ReservationDeposit = 7
}

// Phương thức nào dùng ở kênh nào: một chỗ cho checkout online và quầy POS
public static class PaymentMethodRules
{
    public static bool IsForChannel(PaymentMethods method, SalesChannel channel) => channel switch
    {
        SalesChannel.Store => method.PaymentMethodType is PaymentMethodType.Cash or PaymentMethodType.BankTransfer,
        _ => method.PaymentMethodType is PaymentMethodType.Cod or PaymentMethodType.Online
    };

    // s15v CC1a: checkout online theo cách nhận hàng — giao: COD / online; nhận tại cửa hàng: online / trả tại quầy
    public static bool IsForCheckout(PaymentMethods method, FulfilmentMethod fulfilment) => fulfilment switch
    {
        FulfilmentMethod.StorePickup => method.PaymentMethodType is PaymentMethodType.Online or PaymentMethodType.PayAtStore,
        _ => IsForChannel(method, SalesChannel.Online)
    };

    // Danh sách khách thấy ở checkout online: phương thức đang bật + hợp cách nhận hàng. Phương thức shop đã tắt (vd. MoMo) không hiện;
    // COD bị chặn vì chính sách (hạn mức, bom hàng, thị trường) vẫn hiện kèm lý do qua IsAvailable / UnavailableReason
    public static bool OfferedAtCheckout(PaymentMethods method, FulfilmentMethod fulfilment) =>
        method.isActive && IsForCheckout(method, fulfilment);

    // Trả khi nhận hàng (COD khi giao, trả tại quầy khi nhận tại cửa hàng): xác nhận / đóng gói trước khi có tiền
    public static bool PaysOnHandover(PaymentMethodType type) =>
        type is PaymentMethodType.Cod or PaymentMethodType.PayAtStore;

    // Hoàn tại quầy bằng tiền mặt từ két: phần trả tiền mặt và phần bù trừ hàng đổi (giá trị gốc đã nằm ở đơn cũ)
    public static bool RefundsAsCashAtCounter(PaymentMethodType type) =>
        type is PaymentMethodType.Cash or PaymentMethodType.ExchangeCredit or PaymentMethodType.ReservationDeposit;
}
