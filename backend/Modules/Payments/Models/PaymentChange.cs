public class PaymentChange
{
    public CheckoutChangeType Type { get; set; }

    public int PaymentMethodId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}