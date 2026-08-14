public class PaymentCreationResult
{
    public bool Success{set;get;}
    public string PaymentUrl{set;get;} = null!;
    public string CallbackUrl{set;get;}= null!;
    public string transactionId{set;get;} = null!;
}