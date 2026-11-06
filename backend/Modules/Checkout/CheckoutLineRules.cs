// s15v 1d-online (design/online-line-config.md): dòng phiên checkout = một cấu hình (variant + tùy chọn + ghi chú + add-on); khuyến
// mại và kế hoạch giao hàng vẫn tính theo TỔNG của variant. Một chỗ cho mọi chuyển đổi dòng → variant.
public static class CheckoutLineRules
{
    public const string SamePackagingMessage =
        "Cùng một món chỉ dùng một kiểu add-on đóng gói (hộp / bao bì) trong một đơn: đặt riêng các phần có đóng gói khác.";
    public const string LineRouteMessage = "Món này có nhiều dòng trong phiên checkout: chọn dòng (lines/{lineId}).";

    // Dòng → tổng theo variant cho PromotionEngine / kế hoạch giao hàng; add-on đóng gói của variant = của dòng đầu (G1 đã kiểm)
    public static List<OrderItemDto> ByVariant(IEnumerable<CheckoutItem> lines) =>
        lines.GroupBy(x => x.ProductVariantId)
            .Select(g => new OrderItemDto
            {
                ProductVariantId = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                PackagingAddOnIds = CheckoutPricing.PackagingAddOnIds(g.First().AddOns)
            })
            .ToList();

    // Số lượng cần theo variant (kiểm hàng giao được: VariantPurchaseRules.FirstUndeliverable)
    public static Dictionary<int, int> Needed(IEnumerable<OrderItemDto> items) =>
        items.GroupBy(x => x.ProductVariantId).ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));

    public static List<OrderItemCommand> ByVariantCommands(IEnumerable<CheckoutItem> lines) =>
        ByVariant(lines).Select(x => new OrderItemCommand { ProductVariantId = x.ProductVariantId, Quantity = x.Quantity, PackagingAddOnIds = x.PackagingAddOnIds })
            .ToList();

    // G1: các dòng cùng món phải cùng add-on đóng gói (quy cách kiện tính theo variant)
    public static void EnsureSamePackaging(IEnumerable<CheckoutItem> lines)
    {
        if (lines.GroupBy(x => x.ProductVariantId)
            .Any(g => g.Select(x => string.Join(",", CheckoutPricing.PackagingAddOnIds(x.AddOns))).Distinct().Count() > 1))
            throw new BadRequestException(SamePackagingMessage);
    }

    // Đánh số dòng 1..n theo thứ tự
    public static void Number(IList<CheckoutItem> lines)
    {
        for (var i = 0; i < lines.Count; i++)
            lines[i].LineId = i + 1;
    }

    public static CheckoutItem Line(IEnumerable<CheckoutItem> lines, int lineId) =>
        lines.FirstOrDefault(x => x.LineId == lineId) ?? throw new NotFoundException("Không có dòng này trong phiên checkout.");

    // API cũ theo variant: chỉ khi món có đúng một dòng (G2)
    public static CheckoutItem SingleByVariant(IEnumerable<CheckoutItem> lines, int productVariantId)
    {
        var found = lines.Where(x => x.ProductVariantId == productVariantId).ToList();
        return found.Count switch
        {
            0 => throw new NotFoundException("Sản phẩm không có trong phiên checkout."),
            1 => found[0],
            _ => throw new BadRequestException(LineRouteMessage)
        };
    }

    // Giảm cấp item của variant chia cho các dòng theo tiền hàng (hiển thị ở phiên; tiền thật chia lại ở OrderItemPricing khi đặt);
    // quà của variant hiện ở dòng đầu
    public static void ApplyItemDiscounts(IEnumerable<CheckoutItem> lines, PromotionEvaluationResultDto evaluation, string currency)
    {
        foreach (var group in lines.GroupBy(x => x.ProductVariantId))
        {
            var list = group.ToList();
            var itemPromotion = evaluation.Items.FirstOrDefault(x => x.ProductVariantId == group.Key);
            var discount = itemPromotion?.DiscountAmount ?? 0m;
            var shares = list.Count == 1
                ? new Dictionary<int, decimal> { [0] = discount }
                : MoneyAllocator.Allocate(discount, list.Select((x, i) => (i, x.UnitPrice * x.Quantity)).ToList(), currency);
            for (var i = 0; i < list.Count; i++)
            {
                list[i].DiscountAmount = shares[i];
                list[i].Promotions = itemPromotion?.Promotions ?? [];
                list[i].CheckoutItemGifted = i == 0 ? CheckoutPricing.BuildGiftedItems(itemPromotion?.Promotions) : [];
                list[i].PromotionTotalUnitPrice = list[i].UnitPrice * list[i].Quantity - shares[i];
            }
        }
    }
}
