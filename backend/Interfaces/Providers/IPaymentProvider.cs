using es;

public interface IPaymentProvider
{
    public String PaymentCode{get;}
    Task<PaymentCreationResult> CreatePaymentAsync(
        Payment payment);

    // Task<PaymentVerificationResult> VerifyPaymentAsync(
    //     Payment payment,
    //     string transactionId);

    // Task<RefundResult> RefundAsync(
    //     Payment payment);
}