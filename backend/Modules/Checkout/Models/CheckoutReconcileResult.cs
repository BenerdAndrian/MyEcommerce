public class CheckoutReconcileResultDto
{
    public List<CheckoutChange> CheckoutChanges{set;get;} = [];
    public CheckoutSessionStatus CheckoutStatus{set;get;}
}