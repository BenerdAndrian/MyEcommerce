public class CheckoutCoreResult
{
    public int ShippingMethodId { get; set; }
    public string ShippingMethodName { get; set; } = null!;

    public decimal TotalShippingFee { get; set; }

    public bool IsSupportedCod { get; set; }

    public List<CheckoutShipmentDto> Shipments { get; set; } = [];

    public List<CheckoutPaymentMethodDto> PaymentMethods { get; set; } = [];

    public List<CheckoutShipmentMethodDto> ShipmentMethods { get; set; } = [];
}