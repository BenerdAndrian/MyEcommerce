public class PaymentVerifyResultDto
{
    public bool Sucess{set;get;}
    public int TransactionId{set;get;}
    public string Message{set;get;} = null!;
}