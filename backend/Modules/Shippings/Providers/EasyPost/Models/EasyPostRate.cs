using System.Text.Json.Serialization;

public class EasyPostRate
{
    [JsonPropertyName("id")]
    public string Id { get; set; } =null!;
    
    [JsonPropertyName("object")]
    public string? Object { get; set; }

    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("service")]
    public string? Service { get; set; }

    [JsonPropertyName("carrier")]
    public string? Carrier { get; set; }

    [JsonPropertyName("rate")]
    public decimal Rate { get; set; }

    [JsonPropertyName("currency")]
    public string? Currency { get; set; }

    [JsonPropertyName("retail_rate")]
    public decimal? RetailRate { get; set; }

    [JsonPropertyName("retail_currency")]
    public string? RetailCurrency { get; set; }

    [JsonPropertyName("list_rate")]
    public decimal? ListRate { get; set; }

    [JsonPropertyName("list_currency")]
    public string? ListCurrency { get; set; }

    [JsonPropertyName("billing_type")]
    public string? BillingType { get; set; }

    [JsonPropertyName("delivery_days")]
    public int? DeliveryDays { get; set; }

    [JsonPropertyName("delivery_date")]
    public DateTime? DeliveryDate { get; set; }

    [JsonPropertyName("delivery_date_guaranteed")]
    public bool DeliveryDateGuaranteed { get; set; }

    [JsonPropertyName("est_delivery_days")]
    public int? EstimatedDeliveryDays { get; set; }

    [JsonPropertyName("carrier_account_id")]
    public string? CarrierAccountId { get; set; }
}