using es;

// Quà tặng của promotion (decision 10): dòng OrderItem thật (IsGift, UnitPrice 0, GiftPromotionId),
// lấy từ tồn kho thật của kho đang giao đơn, giữ/xuất kho/hủy như hàng thường.
public partial class OrderService
{
    internal sealed record GiftRequest(int ProductVariantId, int Quantity, int PromotionId, int? SourceVariantId);

    internal sealed record GiftAllocation(GiftRequest Request, int WarehouseId);

    // Kết quả phân bổ quà: quà có hàng + quà bị bỏ vì hết hàng (user s15: bỏ quà, đơn vẫn đặt được)
    internal sealed record GiftAllocationResult(List<GiftAllocation> Allocated, List<GiftRequest> Dropped);

    // Quà tặng từ kết quả PromotionEngine (theo item và theo order), gộp theo (variant, promotion)
    internal static List<GiftRequest> CollectGiftRequests(PromotionEvaluationResultDto evaluation)
    {
        var requests = new List<GiftRequest>();

        foreach (var item in evaluation.Items)
        {
            foreach (var promotion in item.Promotions)
            {
                foreach (var reward in promotion.Rewards)
                {
                    if (reward.Gift is { ProductVariantId: > 0, Quantity: > 0 } gift)
                    {
                        requests.Add(new GiftRequest(gift.ProductVariantId, gift.Quantity, promotion.PromotionId, item.ProductVariantId));
                    }
                }
            }
        }

        foreach (var promotion in evaluation.Order?.Promotions ?? [])
        {
            foreach (var reward in promotion.Rewards)
            {
                if (reward.Gift is { ProductVariantId: > 0, Quantity: > 0 } gift)
                {
                    requests.Add(new GiftRequest(gift.ProductVariantId, gift.Quantity, promotion.PromotionId, null));
                }
            }
        }

        return requests
            .GroupBy(x => (x.ProductVariantId, x.PromotionId))
            .Select(x => new GiftRequest(
                x.Key.ProductVariantId,
                x.Sum(r => r.Quantity),
                x.Key.PromotionId,
                x.First().SourceVariantId))
            .ToList();
    }

    // Chọn kho cho quà tặng trong các kho đã giao đơn này (ưu tiên kho giao item được tặng),
    // còn đủ hàng sau khi trừ chính các dòng hàng của đơn. Không kho nào đủ -> BỎ quà đó (user s15),
    // đơn vẫn đặt được; không bao giờ tạo quà "ảo" không trừ tồn kho.
    private async Task<GiftAllocationResult> AllocateGiftsAsync(
        List<GiftRequest> gifts,
        FulfillmentDraft draft)
    {
        if (gifts.Count == 0)
            return new GiftAllocationResult([], []);

        var stocks = await _stockRepository.GetAllProductVariantStocks(
            gifts.Select(x => x.ProductVariantId).Distinct().ToList());

        return AllocateGifts(gifts, draft, stocks);
    }

    internal static GiftAllocationResult AllocateGifts(
        List<GiftRequest> gifts,
        FulfillmentDraft draft,
        List<Stock> stocks)
    {
        // Lượng đã dùng trong đơn này theo (kho, variant)
        var used = draft.Warehouses.Values
            .SelectMany(w => w.Items.Select(i => (w.WarehouseId, i.ProductVariantId, i.Quantity)))
            .GroupBy(x => (x.WarehouseId, x.ProductVariantId))
            .ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));

        var result = new List<GiftAllocation>();
        var dropped = new List<GiftRequest>();

        foreach (var gift in gifts)
        {
            var preferred =
                gift.SourceVariantId.HasValue &&
                draft.PrimaryWarehouseByVariant.TryGetValue(gift.SourceVariantId.Value, out var source)
                    ? source
                    : (int?)null;

            var candidates = draft.Warehouses.Keys
                .OrderByDescending(x => x == preferred)
                .ThenBy(x => x);

            int? chosen = null;

            foreach (var warehouseId in candidates)
            {
                var stock = stocks.FirstOrDefault(x =>
                    x.WarehouseID == warehouseId &&
                    x.ProductVariantID == gift.ProductVariantId);

                var alreadyUsed = used.GetValueOrDefault((warehouseId, gift.ProductVariantId));

                if (stock != null && stock.Available - alreadyUsed >= gift.Quantity)
                {
                    chosen = warehouseId;
                    break;
                }
            }

            if (chosen == null)
            {
                dropped.Add(gift);
                continue;
            }

            used[(chosen.Value, gift.ProductVariantId)] =
                used.GetValueOrDefault((chosen.Value, gift.ProductVariantId)) + gift.Quantity;

            result.Add(new GiftAllocation(gift, chosen.Value));
        }

        return new GiftAllocationResult(result, dropped);
    }

    // Đổi địa chỉ: kho giao mới không còn quà → bỏ dòng quà khỏi đơn (orphan của Order → EF xóa khi SaveChanges)
    internal static void RemoveDroppedGiftItems(Order order, List<GiftRequest> dropped)
    {
        foreach (var gift in dropped)
        {
            var item = order.OrderItems.FirstOrDefault(x =>
                x.IsGift && x.ProductVariantID == gift.ProductVariantId && x.GiftPromotionId == gift.PromotionId);
            if (item != null)
                order.OrderItems.Remove(item);
        }
    }

    // Ghi chú cho khách về quà đã hết (kết quả đặt hàng / đổi địa chỉ)
    internal static List<string> DroppedGiftNotes(GiftAllocationResult gifts) =>
        gifts.Dropped
            .Select(x => $"Quà tặng (sản phẩm #{x.ProductVariantId} × {x.Quantity}) đã hết hàng nên không kèm theo đơn.")
            .ToList();

    // Gắn quà vào shipment giao hàng đầu tiên của kho đã chọn. Nội dung kiện đổi so với lúc
    // lấy rate -> shipment IsManuallyAdjusted (đóng gói sẽ lấy rate lại). Phí ship khách trả
    // không đổi (quà miễn phí, shop chịu phần chênh).
    internal static void AttachGifts(
        Order order,
        List<GiftAllocation> allocations)
    {
        foreach (var allocation in allocations)
        {
            var request = allocation.Request;

            var giftItem = order.OrderItems.First(x =>
                x.IsGift &&
                x.ProductVariantID == request.ProductVariantId &&
                x.GiftPromotionId == request.PromotionId);

            giftItem.WarehouseId = allocation.WarehouseId;

            var orderWarehouse = order.OrderWarehouses.First(x => x.WarehouseId == allocation.WarehouseId);

            var shipment = orderWarehouse.Shipments
                .Where(x => x.ShippingType == ShippingType.DeliveryShipment)
                .OrderBy(x => x.ShipmentNumber)
                .First();

            var parcel = shipment.Parcels.First();

            var warehouseItem = new OrderWarehouseItem
            {
                ProductVariantId = request.ProductVariantId,
                OrderItemId = giftItem.Id,
                Quantity = request.Quantity,
                Type = OrderWarehouseItemType.Gift,
                CheckoutShippingType = shipment.CheckoutShippingMethod ?? ShippingMethodType.Economy,
                CheckoutShippingRatePerUnit = 0m,
                CheckoutShippingData = new CheckoutShippingData
                {
                    ShippingMethod = shipment.CheckoutShippingMethodName ?? string.Empty,
                    ShippingCarrier = shipment.CheckoutCarrier ?? string.Empty,
                    DeliveryDays = shipment.CheckoutDeliveryDays ?? 0
                }
            };

            orderWarehouse.Items.Add(warehouseItem);
            orderWarehouse.TotalQuantity += request.Quantity;

            parcel.ParcelItems.Add(new ParcelItem
            {
                ProductVariantId = request.ProductVariantId,
                OrderItemId = giftItem.Id,
                OrderWarehouseItem = warehouseItem,
                Quantity = request.Quantity
            });

            shipment.IsManuallyAdjusted = true;
        }
    }
}
