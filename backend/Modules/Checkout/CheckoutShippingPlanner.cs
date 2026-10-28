// s15v CC1a: một chỗ chọn phương án vận chuyển theo cách nhận hàng của phiên checkout — tính lại phiên (CheckoutCalculationService)
// và đặt đơn (OrderService) cùng gọi, để hai bên luôn ra cùng phương án / cùng phí.
public sealed record CheckoutShippingPlan(ShippingPlan Plan, PickupStoreSnapshot? PickupStore);

public interface ICheckoutShippingPlanner
{
    Task<CheckoutShippingPlan> BuildAsync(CheckoutSession session, List<OrderItemDto> items, CancellationToken ct = default);
}

public sealed class CheckoutShippingPlanner(IShippingOptionService shipping, IStorePickupPlanner pickup) : ICheckoutShippingPlanner
{
    public async Task<CheckoutShippingPlan> BuildAsync(CheckoutSession session, List<OrderItemDto> items, CancellationToken ct = default)
    {
        if (session.FulfilmentMethod == FulfilmentMethod.StorePickup)
        {
            var storeId = session.PickupStoreId ?? throw new BadRequestException("Chưa chọn cửa hàng nhận hàng.");
            var result = await pickup.BuildPlanAsync(storeId, items, ct);
            return new CheckoutShippingPlan(result.Plan, result.Store);
        }

        if (session.UserAddress == null)
            throw new BadRequestException("Checkout chưa có địa chỉ giao hàng.");
        return new CheckoutShippingPlan(
            await shipping.BuildShippingPlanAsync(items, session.UserAddress, ShippingInsurance.UnitValues(session)), null);
    }
}
