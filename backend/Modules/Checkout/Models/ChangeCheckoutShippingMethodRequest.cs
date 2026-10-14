// Đổi phương thức vận chuyển trong checkout session.
// ProductVariantId null -> áp cho mọi item hỗ trợ method đó.
public class ChangeCheckoutShippingMethodRequest
{
    public int? ProductVariantId { get; set; }

    public ShippingMethodType Method { get; set; }
}
