public class EasyPostBuyLabelShipmentResponse
{
    public string Id { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public string Status { get; set; } = null!;

    public string? TrackingCode { get; set; }

    public EasyPostBuyLabelRateResponse? SelectedRate { get; set; }

    public EasyPostTrackerResponse? Tracker { get; set; }

    public EasyPostPostageLabelResponse? PostageLabel { get; set; }
}