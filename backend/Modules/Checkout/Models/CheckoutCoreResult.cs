using es;

public class CheckoutCoreResult
{
    public List<ItemShippingOptionDto> ItemShippingOptions { get; set; } = [];

    public List<CheckoutPaymentMethodDto> PaymentMethods { get; set; } = [];

    public int DefaultPaymentMethodId { get; set; } 
    public decimal TotalShippingFee{set;get;}
    // s15v F&B 1b+: giao tận nơi không được → phiên mở ở cửa hàng này, kèm lý do không giao
    public PickupStoreSnapshot? PickupStore{set;get;}
    public string? DeliveryUnavailableReason{set;get;}
}
