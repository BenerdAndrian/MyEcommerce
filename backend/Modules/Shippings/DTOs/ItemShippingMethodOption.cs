public class ItemShippingMethodOption
{
    public ShippingMethodType Method { get; set; }

    public decimal TotalShippingFee  { get; set; }

    public int DeliveryDays { get; set; }

    public bool DeliveryDateGuaranteed { get; set; }

    public DateTime? DeliveryDate { get; set; }
}