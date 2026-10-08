public interface IShippingReconcileService
{
    Task<List<ShippingChange>>
        CheckoutReconcileAsync(
            ShippingReconcileInput input);
}