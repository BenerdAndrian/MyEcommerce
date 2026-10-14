// Rate khách đã chọn lúc checkout cho 1 shipment (snapshot để so với rate mua label thực tế)
public class CheckoutShippingInfoDto
{
    public ShippingMethodType? Method { get; set; }

    public string? Carrier { get; set; }

    public string? Service { get; set; }

    public int? DeliveryDays { get; set; }

    public decimal Rate { get; set; }

    public string? Currency { get; set; }

    public bool? DeliveryDateGuaranteed { get; set; }
}
