public class ShipmentManagementCache
{
    public int ShipmentId { get; set; }

    public ShippingRateResponse? ActualRates { get; set; }

    public string? SelectedRateId { get; set; }

    public DateTime? RateCalculatedAt { get; set; }
}