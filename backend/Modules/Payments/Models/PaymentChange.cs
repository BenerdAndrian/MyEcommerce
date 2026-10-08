public class PaymentChange
{
    public PaymentChangeType Type { get; set; }

    public int PaymentMethodId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}