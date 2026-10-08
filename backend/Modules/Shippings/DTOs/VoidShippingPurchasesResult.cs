public class VoidShippingPurchasesResult
{
    public bool Success { get; set; }

    public List<VoidShippingPurchaseItemResult> Results { get; set; } = [];
}

public class VoidShippingPurchaseItemResult
{
    public int ShipmentId { get; set; }

    public bool Success { get; set; }

    public string? ErrorMessage { get; set; }
}