// Trang sản phẩm: từng phiên bản mua online được theo cách nào (giao tận nơi / nhận tại cửa hàng / hết hàng),
// để khách biết ngay khi chọn phiên bản thay vì vào trang thanh toán mới báo lỗi.
// Cùng nguồn tồn với checkout (ISellableStock: tồn bán được, trừ hàng hết hạn, món làm khi gọi) và cùng luật kho
// (WarehouseFulfilmentRules.CanShipOnlineOrders cho giao hàng, IStorePickupPlanner cho nhận tại cửa hàng).

// User 2026-11-06: bán online luôn phải giao tận nơi được; nhận tại cửa hàng chỉ là lựa chọn thêm. Hàng chỉ còn ở kho cửa hàng
// (không giao được) = hết hàng online (OnStock false), dù cửa hàng còn hàng.
public sealed record VariantPurchaseOptions(bool Delivery, bool Pickup)
{
    public static readonly VariantPurchaseOptions None = new(false, false);
    public bool OnStock => Delivery;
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

    // Đơn online mua được khi mỗi phiên bản còn đủ số lượng ở các kho giao hàng (cộng các kho: phân bổ được tách kho).
    // Thiếu → không mở nhận tại cửa hàng thay thế (không bao giờ chỉ-nhận). Trả phiên bản đầu tiên thiếu, null = đủ.
    public static int? FirstUndeliverable(
        IReadOnlyDictionary<int, int> needed,
        IEnumerable<(int VariantId, int WarehouseId, int Available)> stocks,
        IReadOnlySet<int> deliveryWarehouseIds)
    {
        var deliverable = stocks
            .Where(x => x.Available > 0 && deliveryWarehouseIds.Contains(x.WarehouseId))
            .GroupBy(x => x.VariantId)
            .ToDictionary(x => x.Key, x => x.Sum(s => s.Available));
        foreach (var (variantId, quantity) in needed)
            if (deliverable.GetValueOrDefault(variantId) < quantity)
                return variantId;
        return null;
    }
}

public interface IVariantPurchaseAvailability
{
    Task<IReadOnlyDictionary<int, VariantPurchaseOptions>> ForVariantsAsync(
        IReadOnlyCollection<int> variantIds, CancellationToken ct = default);

    // 400 khi có phiên bản không đủ hàng ở kho giao hàng (checkout / đổi sang nhận tại cửa hàng)
    Task EnsureDeliverableAsync(IReadOnlyDictionary<int, int> needed, CancellationToken ct = default);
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
        var delivery = await DeliveryWarehousesAsync(stocks.Select(x => x.WarehouseID).Distinct().ToList());

        return VariantPurchaseRules.Resolve(
            variantIds,
            stocks.Select(x => (x.ProductVariantID, x.WarehouseID, x.Available)),
            delivery,
            await pickup.PickupWarehouseIdsAsync(ct));
    }

    public async Task EnsureDeliverableAsync(IReadOnlyDictionary<int, int> needed, CancellationToken ct = default)
    {
        if (needed.Count == 0)
            return;
        var stocks = (await sellableStock.ForVariantsAsync(needed.Keys.ToList(), ct)).Where(x => x.Available > 0).ToList();
        var delivery = await DeliveryWarehousesAsync(stocks.Select(x => x.WarehouseID).Distinct().ToList());
        if (VariantPurchaseRules.FirstUndeliverable(needed, stocks.Select(x => (x.ProductVariantID, x.WarehouseID, x.Available)), delivery) != null)
            throw new BadRequestException(OnlineOutOfStockMessage);
    }

    public const string OnlineOutOfStockMessage =
        "Một hoặc một vài sản phẩm không đủ hàng để giao tận nơi (hàng chỉ còn ở cửa hàng chưa bán online). Vui lòng giảm số lượng hoặc chọn sản phẩm khác.";

    // Kho giao tận nơi được: nhận đơn online + có phương thức vận chuyển dùng được (WarehouseFulfilmentRules.CanShipOnlineOrders)
    private async Task<HashSet<int>> DeliveryWarehousesAsync(List<int> warehouseIds)
    {
        if (warehouseIds.Count == 0)
            return [];
        var withMethods = await shippingMethods.GetWarehouseIdsWithEligibleMethodsAsync(warehouseIds);
        return (await warehouses.GetByWarehouseIds(warehouseIds))
            .Where(x => WarehouseFulfilmentRules.CanShipOnlineOrders(x, withMethods))
            .Select(x => x.Id)
            .ToHashSet();
    }
}
