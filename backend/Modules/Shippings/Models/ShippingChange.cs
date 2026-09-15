public class ShippingChange
{
    public CheckoutChangeType Type { get; set; }

    public int? ShippingMethodId { get; set; }

    public decimal? OldShippingFee { get; set; }

    public decimal? NewShippingFee { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}