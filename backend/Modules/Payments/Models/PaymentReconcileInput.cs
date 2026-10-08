public class PaymentReconcileInput
{
    public int PaymentMethodId { get; set; }

    public string PaymentName { get; set; } = null!;

    public string PaymentCode { get; set; } = null!;

    public bool IsActive { get; set; }

    public bool IsOnline { get; set; }
}