using System.Text.Json.Serialization;

public class EasyPostCreateOrderRequest
{
    [JsonPropertyName("order")]
    public EasyPostOrder Order { get; set; } = null!;
}

public class EasyPostOrder
{
    [JsonPropertyName("to_address")]
    public EasyPostAddress ToAddress { get; set; } = null!;

    [JsonPropertyName("from_address")]
    public EasyPostAddress FromAddress { get; set; } = null!;

    [JsonPropertyName("shipments")]
    public List<EasyPostOrderShipment> Shipments { get; set; } = [];
}

public class EasyPostOrderShipment
{
    [JsonPropertyName("parcel")]
    public EasyPostParcel Parcel { get; set; } = null!;
}

