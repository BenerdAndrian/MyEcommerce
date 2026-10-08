using es;

public class CheckoutCoreResult
{
    public List<ItemShippingOptionDto> ItemShippingOptions { get; set; } = [];

    public List<CheckoutPaymentMethodDto> PaymentMethods { get; set; } = [];

    public int DefaultPaymentMethodId { get; set; } 
    public decimal TotalShippingFee{set;get;}
}
