// Trang sản phẩm: từng phiên bản mua online được theo cách nào (giao tận nơi / nhận tại cửa hàng / hết hàng),
// để khách biết ngay khi chọn phiên bản thay vì vào trang thanh toán mới báo lỗi.
// Cùng nguồn tồn với checkout (ISellableStock: tồn bán được, trừ hàng hết hạn, món làm khi gọi) và cùng luật kho
// (WarehouseFulfilmentRules.CanShipOnlineOrders cho giao hàng, IStorePickupPlanner cho nhận tại cửa hàng).

public sealed record VariantPurchaseOptions(bool Delivery, bool Pickup)
{
    public static readonly VariantPurchaseOptions None = new(false, false);
    public bool OnStock => Delivery || Pickup;
}

public static class VariantPurchaseRules
{
    // Luật thuần: phiên bản giao được nếu còn tồn ở kho giao hàng; nhận tại cửa hàng được nếu còn tồn ở kho của cửa hàng nhận đơn
    public static Dictionary<int, VariantPurchaseOptions> Resolve(
        IEnumerable<int> variantIds,
        IEnumerable<(int VariantId, int WarehouseId, int Available)> stocks,
        IReadOnlySet<int> deliveryWarehouseIds,
        IReadOnlySet<int> pickupWarehouseIds)
    {
        var inStock = stocks.Where(x => x.Available > 0).ToList();
        return variantIds.Distinct().ToDictionary(
            id => id,
            id => new VariantPurchaseOptions(
                Delivery: inStock.Any(x => x.VariantId == id && deliveryWarehouseIds.Contains(x.WarehouseId)),
                Pickup: inStock.Any(x => x.VariantId == id && pickupWarehouseIds.Contains(x.WarehouseId))));
    }
}

public interface IVariantPurchaseAvailability
{
    Task<IReadOnlyDictionary<int, VariantPurchaseOptions>> ForVariantsAsync(
        IReadOnlyCollection<int> variantIds, CancellationToken ct = default);
}

public sealed class VariantPurchaseAvailability(
    ISellableStock sellableStock,
    IWarehouseRepository warehouses,
    IWarehouseShippingMethodRepository shippingMethods,
    IStorePickupPlanner pickup) : IVariantPurchaseAvailability
{
    public async Task<IReadOnlyDictionary<int, VariantPurchaseOptions>> ForVariantsAsync(
        IReadOnlyCollection<int> variantIds, CancellationToken ct = default)
    {
        if (variantIds.Count == 0)
            return new Dictionary<int, VariantPurchaseOptions>();

        var stocks = (await sellableStock.ForVariantsAsync(variantIds, ct)).Where(x => x.Available > 0).ToList();
        var warehouseIds = stocks.Select(x => x.WarehouseID).Distinct().ToList();

        var delivery = new HashSet<int>();
        if (warehouseIds.Count > 0)
        {
            var withMethods = await shippingMethods.GetWarehouseIdsWithEligibleMethodsAsync(warehouseIds);
            delivery = (await warehouses.GetByWarehouseIds(warehouseIds))
                .Where(x => WarehouseFulfilmentRules.CanShipOnlineOrders(x, withMethods))
                .Select(x => x.Id)
                .ToHashSet();
        }

        return VariantPurchaseRules.Resolve(
            variantIds,
            stocks.Select(x => (x.ProductVariantID, x.WarehouseID, x.Available)),
            delivery,
            await pickup.PickupWarehouseIdsAsync(ct));
    }
}
