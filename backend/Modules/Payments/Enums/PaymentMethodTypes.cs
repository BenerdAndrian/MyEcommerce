using es;

public enum PaymentMethodType
{
    Cod = 1,
    Online = 2,
    // Chuyển khoản tại quầy (POS, xác nhận tay bởi StoreManager; P2 sau này: webhook ngân hàng)
    BankTransfer = 3,
    // Tiền mặt tại quầy (POS)
    Cash = 4
}

// Phương thức nào dùng ở kênh nào: một chỗ cho checkout online và quầy POS
public static class PaymentMethodRules
{
    public static bool IsForChannel(PaymentMethods method, SalesChannel channel) => channel switch
    {
        SalesChannel.Store => method.PaymentMethodType is PaymentMethodType.Cash or PaymentMethodType.BankTransfer,
        _ => method.PaymentMethodType is PaymentMethodType.Cod or PaymentMethodType.Online
    };
}
