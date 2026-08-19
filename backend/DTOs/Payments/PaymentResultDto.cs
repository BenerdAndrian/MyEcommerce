public class PaymentResultDto
{
        public int PaymentId{set;get;}
        public int PaymentMethodId{set;get;}
        public string PaymentMethodName{set;get;}
        public string? ProviderTransactionId{set;get;} = null!;
        public PaymentStatus PaymentStatus{set;get;} 
        public int OrderId{set;get;}
        public decimal Amount{set;get;}
        public DateTime? PaidAt{set;get;}
        public DateTime CreatedAt{set;get;}
}