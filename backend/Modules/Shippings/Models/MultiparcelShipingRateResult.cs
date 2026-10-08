public class MultiParcelShippingRateResult
{
    public string OrderId { get; set; } = null!;

    public List<ShippingRateResult> ShippingRates { get; set; }
        = new();
}