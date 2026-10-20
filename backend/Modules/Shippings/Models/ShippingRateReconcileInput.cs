public class ShippingRateReconcileInput
{
    public int ShippingMethodId { get; set; }

    public string ShippingCode { get; set; } = null!;

    public decimal Rate { get; set; }

    public DateTime? EstimatedDeliveryDate { get; set; }
}