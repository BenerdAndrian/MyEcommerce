using es;

// Quà tặng của promotion (decision 10) — một chỗ cho mọi kênh bán (đặt online, bán tại quầy): lấy yêu cầu quà từ kết quả
// PromotionEngine, chia vào tồn kho thật (hết hàng → BỎ quà, đơn vẫn đặt — user s15), dựng dòng OrderItem quà, ghi chú quà bị bỏ.
internal sealed record GiftRequest(int ProductVariantId, int Quantity, int PromotionId, int? SourceVariantId);

internal sealed record GiftAllocation(GiftRequest Request, int WarehouseId);

// Kết quả phân bổ quà: quà có hàng + quà bị bỏ vì hết hàng
internal sealed record GiftAllocationResult(List<GiftAllocation> Allocated, List<GiftRequest> Dropped);

internal static class OrderGiftRules
{
    // Quà tặng từ kết quả PromotionEngine (theo item và theo order), gộp theo (variant, promotion)
    public static List<GiftRequest> CollectGiftRequests(PromotionEvaluationResultDto? evaluation)
    {
        if (evaluation == null)
            return [];

        var requests = new List<GiftRequest>();

        foreach (var item in evaluation.Items)
            foreach (var promotion in item.Promotions)
                foreach (var reward in promotion.Rewards)
                    if (reward.Gift is { ProductVariantId: > 0, Quantity: > 0 } gift)
                        requests.Add(new GiftRequest(gift.ProductVariantId, gift.Quantity, promotion.PromotionId, item.ProductVariantId));

        foreach (var promotion in evaluation.Order?.Promotions ?? [])
            foreach (var reward in promotion.Rewards)
                if (reward.Gift is { ProductVariantId: > 0, Quantity: > 0 } gift)
                    requests.Add(new GiftRequest(gift.ProductVariantId, gift.Quantity, promotion.PromotionId, null));

        return requests
            .GroupBy(x => (x.ProductVariantId, x.PromotionId))
            .Select(x => new GiftRequest(
                x.Key.ProductVariantId,
                x.Sum(r => r.Quantity),
                x.Key.PromotionId,
                x.First().SourceVariantId))
            .ToList();
    }

    // Một kho duy nhất (bán tại quầy: kho của cửa hàng). `free` = số còn bán được theo variant SAU khi trừ chính các dòng hàng
    // của đơn; quà trừ dần theo thứ tự yêu cầu (cùng variant là quà của nhiều promotion). Không đủ → bỏ quà đó.
    public static GiftAllocationResult AllocateAtWarehouse(List<GiftRequest> gifts, int warehouseId, IReadOnlyDictionary<int, int> free)
    {
        var left = free.ToDictionary(x => x.Key, x => x.Value);
        var allocated = new List<GiftAllocation>();
        var dropped = new List<GiftRequest>();

        foreach (var gift in gifts)
        {
            var available = left.GetValueOrDefault(gift.ProductVariantId);
            if (available < gift.Quantity)
            {
                dropped.Add(gift);
                continue;
            }

            left[gift.ProductVariantId] = available - gift.Quantity;
            allocated.Add(new GiftAllocation(gift, warehouseId));
        }

        return new GiftAllocationResult(allocated, dropped);
    }

    // Dòng quà: giá 0, không có giá trị hoàn tiền, gắn promotion đã tặng
    public static OrderItem NewGiftItem(GiftAllocation allocation) => new()
    {
        ProductVariantID = allocation.Request.ProductVariantId,
        Quantity = allocation.Request.Quantity,
        UnitPrice = 0m,
        IsGift = true,
        GiftPromotionId = allocation.Request.PromotionId,
        WarehouseId = allocation.WarehouseId
    };

    // Quà yêu cầu nhưng không có dòng quà trên đơn (đã bị bỏ vì hết hàng) — dựng lại từ đánh giá khuyến mại đã lưu trên đơn
    public static List<GiftRequest> MissingGifts(PromotionEvaluationResultDto? evaluation, IEnumerable<OrderItem> items)
    {
        var present = items.Where(x => x.IsGift && x.GiftPromotionId.HasValue)
            .Select(x => (x.ProductVariantID, x.GiftPromotionId!.Value)).ToHashSet();
        return CollectGiftRequests(evaluation).Where(x => !present.Contains((x.ProductVariantId, x.PromotionId))).ToList();
    }

    // Ghi chú cho khách về quà đã hết (kết quả đặt hàng / đổi địa chỉ / phiếu tại quầy)
    public static List<string> DroppedGiftNotes(IEnumerable<GiftRequest> dropped) =>
        dropped
            .Select(x => $"Quà tặng (sản phẩm #{x.ProductVariantId} × {x.Quantity}) đã hết hàng nên không kèm theo đơn.")
            .ToList();

    public static List<string> DroppedGiftNotes(GiftAllocationResult gifts) => DroppedGiftNotes(gifts.Dropped);
}
