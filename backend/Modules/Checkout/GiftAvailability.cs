// Đánh dấu quà tặng còn/hết hàng trong checkout session trước khi lưu Redis (user s15: hết quà thì bỏ quà, vẫn cho đặt).
// Một chỗ cho mọi đường lưu session (tạo từ giỏ / mua ngay / mỗi thao tác đổi). Một truy vấn tồn kho cho cả session.
public interface IGiftAvailability
{
    Task MarkAsync(CheckoutSession session);
}

public sealed class GiftAvailability(IStockRepository stocks) : IGiftAvailability
{
    public const string OutOfStockNote = "Quà tặng đã hết hàng, đơn vẫn đặt được nhưng không kèm quà này.";

    public async Task MarkAsync(CheckoutSession session)
    {
        var gifts = (session.OrderGifted ?? [])
            .Concat(session.CheckoutItems.SelectMany(x => x.CheckoutItemGifted ?? []))
            .ToList();
        if (gifts.Count == 0)
            return;

        var available = (await stocks.GetAllProductVariantStocks(gifts.Select(x => x.ProductVariantId).Distinct().ToList()))
            .GroupBy(x => x.ProductVariantID)
            .ToDictionary(x => x.Key, x => x.Sum(s => Math.Max(0, s.Available)));

        // Quà là hàng đang bán (mua 5 tặng 1 cùng phiên bản): phần khách mua chiếm tồn trước quà
        foreach (var bought in session.CheckoutItems.GroupBy(x => x.ProductVariantId))
            if (available.ContainsKey(bought.Key))
                available[bought.Key] -= bought.Sum(x => x.Quantity);

        // Cùng một variant có thể là quà của nhiều promotion: trừ dần theo thứ tự hiển thị
        foreach (var gift in gifts)
        {
            var left = available.GetValueOrDefault(gift.ProductVariantId);
            gift.IsAvailable = left >= gift.Quantity;
            gift.Note = gift.IsAvailable ? null : OutOfStockNote;
            if (gift.IsAvailable)
                available[gift.ProductVariantId] = left - gift.Quantity;
        }
    }
}
