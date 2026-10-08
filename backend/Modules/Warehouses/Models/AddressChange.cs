public class AddressChange
{
    public CheckoutChangeType Type { get; set; }

    public int UserAddressId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}

