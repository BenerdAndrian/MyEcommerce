using System.Text.Json.Serialization;

public class EasyPostCreateShipmentRequest
{
    [JsonPropertyName("shipment")]
    public EasyPostShipment Shipment { get; set; } = null!;
}