public class ShippingAdjustmentDto
{
    public decimal CheckoutRate { get; set; }

    public decimal FinalRate { get; set; }

    public decimal DifferenceAmount { get; set; }

    public string Currency { get; set; } = null!;

    public bool IsOverridden { get; set; }

    public string? Reason { get; set; }
}