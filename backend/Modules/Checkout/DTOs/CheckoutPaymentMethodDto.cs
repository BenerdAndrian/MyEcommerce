public class CheckoutPaymentMethodDto
{
    public int PaymentMethodId { get; set; }
    public string Name { get; set; } = null!;

    public bool IsAvailable { get; set; }
    public bool IsDefault { get; set; }

    
}