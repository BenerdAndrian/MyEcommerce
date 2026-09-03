public class CheckoutShipmentMethodDto
{
    public int ShipmentMethodId { get; set; }
    public string Name { get; set; } = null!;

    public bool IsAvailable { get; set; }
    public bool IsDefault { get; set; }

    public string? UnavailableReason { get; set; }

}
