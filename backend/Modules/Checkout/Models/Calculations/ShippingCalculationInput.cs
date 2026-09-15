public class ShippingCalculationInput
{
    public int UserAddressId { get; set; }

    public int ShippingMethodId { get; set; }

    public List<CheckoutShipmentCache> Shipments { get; set; } = [];
}