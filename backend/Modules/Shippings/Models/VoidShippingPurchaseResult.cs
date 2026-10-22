public class VoidShippingPurchaseResult
{

    public string? ExternalOrderId { get; set; }

     public List<VoidExternalRefund> ExternalRefunds { get; set; } = [];
}
