using es;

public interface IShipmentMethodRepository : IBaseRepository<ShippingMethod>
{
    // Phương thức hỏa tốc đang active (null nếu admin chưa cấu hình)
    Task<ShippingMethod?> GetSuperFastMethod();

    Task<List<ShippingMethod>> GetForCheckoutReconcileAsync(List<int> shippingMethodIds);
}
