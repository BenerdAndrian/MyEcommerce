// Giá ship hiện tại của provider cho 1 phương thức, dùng để so với giá trong checkout session
public class ShippingRateReconcileResult
{
    public int ShippingMethodId { get; set; }

    public string ShippingCode { get; set; } = null!;

    public decimal Rate { get; set; }

    public DateTime? EstimatedDeliveryDate { get; set; }
}
