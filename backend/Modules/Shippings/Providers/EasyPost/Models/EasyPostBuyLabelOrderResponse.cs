public class EasyPostBuyLabelOrderResponse
{
    public string Id { get; set; } = null!;

    public string Object { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<EasyPostBuyLabelShipmentResponse> Shipments { get; set; }
        = [];
}