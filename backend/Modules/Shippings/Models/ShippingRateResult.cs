public class ShippingRateResult
{
    public ShippingMethodType Method{set;get;} = ShippingMethodType.NotClassiFied;
    public string Service { get; set; } = string.Empty;

    public string Carrier { get; set; } = string.Empty;

    public decimal Rate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public int? DeliveryDays { get; set; }

    public DateTime DeliveryDateGuaranteed { get; set; }
}