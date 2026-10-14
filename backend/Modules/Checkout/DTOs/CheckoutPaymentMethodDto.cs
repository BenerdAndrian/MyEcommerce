public class CheckoutPaymentMethodDto
{
    public int PaymentMethodId { get; set; }
    public string Name { get; set; } = null!;

    public string Code { get; set; } = null!;

    public bool IsOnline { get; set; }

    public bool IsAvailable { get; set; }
    public bool IsDefault { get; set; }

    
}