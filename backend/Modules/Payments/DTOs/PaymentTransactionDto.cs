public class PaymentTransactionResultDto
{
     public int PaymentTransactionId{set;get;}
    public int PaymentId{set;get;}
    public int OrderId{set;get;}
    public PaymentStatus PaymentStatus{set;get;}
    public int PaymentMethodId{set;get;}
    public string PaymentMethodName{set;get;} = null!;  
    public decimal Amount{set;get;}
    public string? ProviderTransactionId{set;get;} = null!;
    public DateTime CreatedAt{set;get;}
}