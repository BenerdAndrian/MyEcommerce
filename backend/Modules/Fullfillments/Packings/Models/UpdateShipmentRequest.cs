public class UpdateShipmentRequest
{
    public string? FulfillmentShippingMethod { get; set; }

    public decimal? FulfillmentShippingRate { get; set; }

    public string? FulfillmentCurrency { get; set; }

    public bool IsShippingPreferenceOverridden { get; set; }

    public string? ShippingOverrideReason { get; set; }

    public string? ShippingProvider { get; set; }

    public string? ProviderShipmentId { get; set; }

    public string? TrackingNumber { get; set; }

    public string? LabelUrl { get; set; }

    public DateTime? LabelPurchasedAt { get; set; }
}