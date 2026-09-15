using System.Text.Json.Serialization;

public class EasyPostRateResponseDto
{
    [JsonPropertyName("object")]
    public string Object { get; set; } = string.Empty;

    [JsonPropertyName("mode")]
    public string Mode { get; set; } = string.Empty;

    [JsonPropertyName("service")]
    public string Service { get; set; } = string.Empty;

    [JsonPropertyName("carrier")]
    public string Carrier { get; set; } = string.Empty;

    [JsonPropertyName("rate")]
    public decimal Rate { get; set; }

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = string.Empty;

    [JsonPropertyName("retail_rate")]
    public decimal RetailRate { get; set; }

    [JsonPropertyName("retail_currency")]
    public string RetailCurrency { get; set; } = string.Empty;

    [JsonPropertyName("list_rate")]
    public decimal ListRate { get; set; }

    [JsonPropertyName("list_currency")]
    public string ListCurrency { get; set; } = string.Empty;

    [JsonPropertyName("billing_type")]
    public string BillingType { get; set; } = string.Empty;

    [JsonPropertyName("delivery_days")]
    public int DeliveryDays { get; set; }

    [JsonPropertyName("delivery_date")]
    public DateTime? DeliveryDate { get; set; }

    [JsonPropertyName("delivery_date_guaranteed")]
    public bool DeliveryDateGuaranteed { get; set; }

    [JsonPropertyName("est_delivery_days")]
    public int EstDeliveryDays { get; set; }

    [JsonPropertyName("carrier_account_id")]
    public string CarrierAccountId { get; set; } = string.Empty;
}