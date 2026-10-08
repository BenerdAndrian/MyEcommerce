public class ShippingRateResultClassified
{
    public string RateId{set;get;}=null!;
    public ShippingMethodType Method{set;get;} = ShippingMethodType.NotClassiFied;
    
    public string Service { get; set; } = null!;
    
    public string Carrier { get; set; } = string.Empty;

    public decimal Rate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public int? DeliveryDays { get; set; }

    public bool DeliveryDateGuaranteed { get; set; }
}