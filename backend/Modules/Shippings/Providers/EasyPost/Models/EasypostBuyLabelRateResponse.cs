public class EasyPostBuyLabelRateResponse
{
    public string Id { get; set; } = null!;

    public string Service { get; set; } = null!;

    public string Carrier { get; set; } = null!;

    public string Rate { get; set; } = null!;

    public string Currency { get; set; } = null!;

    public int? DeliveryDays { get; set; }

    public bool DeliveryDateGuaranteed { get; set; }
}