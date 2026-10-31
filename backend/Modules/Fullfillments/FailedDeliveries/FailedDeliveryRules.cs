// Luật thuần của giao thất bại (DF2–DF4). Mọi luồng gọi lại đây, không tính lại ở chỗ khác.
public static class FailedDeliveryRules
{
    // Thao tác với hãng / nhận hàng hoàn chỉ khi kiện của shipment đang giao thất bại / đã hoàn (không động vào kiện đang giao bình thường)
    public static bool IsFailed(ParcelStatus status) => status is ParcelStatus.DeliveryFailed or ParcelStatus.Returned;

    // DF2: phiếu nhận lại phải khớp đúng số lượng từng dòng trong các kiện của shipment (tốt + hỏng = số đã gửi)
    public static void EnsureReceiptMatches(IReadOnlyDictionary<int, int> shippedByOrderItem, IReadOnlyCollection<FailedDeliveryReceiptLine> lines)
    {
        if (lines.Any(x => x.Good < 0 || x.Damaged < 0))
            throw new BadRequestException("Số lượng nhận lại không được âm.");
        var counted = lines.GroupBy(x => x.OrderItemId).ToDictionary(x => x.Key, x => x.Sum(l => l.Good + l.Damaged));
        if (counted.Keys.Except(shippedByOrderItem.Keys).Any())
            throw new BadRequestException("Có dòng hàng không thuộc kiện giao thất bại này.");
        foreach (var (orderItemId, shipped) in shippedByOrderItem)
            if (counted.GetValueOrDefault(orderItemId) != shipped)
                throw new BadRequestException($"Dòng hàng #{orderItemId}: tốt + hỏng phải bằng {shipped} (số đã gửi đi).");
    }

    // DF3: khoản hoàn của phần hàng đã hoàn về. Lỗi shop / hãng → tiền hàng + phí ship; lỗi khách → tiền hàng − phí hoàn (giữ phí ship)
    public static (decimal Product, decimal Shipping) Refund(decimal product, decimal shipping, FailedDeliveryFault fault, decimal returnFee) =>
        fault == FailedDeliveryFault.ShopOrCarrier
            ? (product, shipping)
            : (product - Math.Min(product, Math.Max(0m, returnFee)), 0m);
}

public class FailedDeliveryReceiptLine
{
    public int OrderItemId { get; set; }
    public int Good { get; set; }
    public int Damaged { get; set; }
}
