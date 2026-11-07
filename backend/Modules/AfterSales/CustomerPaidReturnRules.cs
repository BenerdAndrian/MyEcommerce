using es;

// Trả hàng vì lý do phía khách (user 2026-11-01, design/change-of-mind-returns.md): đổi ý / không giống hình ảnh.
// Khách chịu phí ship trả (trừ vào tiền hoàn hoặc trả trước phần chênh), shop không bù; không hoàn phí ship lượt giao;
// hạn riêng; sản phẩm có thể tắt; đạt kiểm định → nhập lại kho. Luật thuần — mọi luồng gọi lại đây.
public static class CustomerPaidReturnRules
{
    public static bool IsCustomerPaid(ReturnReason reason) =>
        reason is ReturnReason.ChangeOfMind or ReturnReason.NotAsPictured;

    // CM4 hạn + công tắc (0 = tắt), CM6 cờ sản phẩm, add-on cá nhân hóa (s15r D8)
    public static void EnsureAllowed(OrderItem item, bool productReturnable, int windowDays, DateTime now)
    {
        if (windowDays <= 0)
            throw new BadRequestException("Shop chưa nhận trả hàng vì đổi ý / không giống hình ảnh.");
        if (!productReturnable)
            throw new BadRequestException("Sản phẩm này không nhận trả vì đổi ý / không giống hình ảnh; hàng lỗi hoặc giao sai vẫn được hỗ trợ.");
        if (item.DeliveredAt is not { } delivered || delivered.AddDays(windowDays) < now)
            throw new BadRequestException($"Đã quá {windowDays} ngày kể từ khi nhận hàng: không trả được vì đổi ý / không giống hình ảnh.");
        OrderItemLifecycleRules.EnsureChangeOfMindAllowed(item);
    }

    // Tiền hàng dự kiến hoàn cho số lượng trả: giá thực trả (rule 15), không gồm phí ship lượt giao (CM3).
    // ReturnedQuantity đã gồm phần hủy tại quầy (OrderItem) → đơn vị đã hoàn = ReturnedQuantity.
    // alreadyRecorded: lần trả này đã được cộng vào ReturnedQuantity (ghi bù nghĩa vụ sau kiểm định) → bỏ chính nó khỏi phần đã hoàn
    public static decimal ProductRefund(OrderItem item, int quantity, string currency, bool alreadyRecorded = false) =>
        OrderItemPricing.ShareForUnits(
            OrderItemPricing.PaidProductAmount(item), item.Quantity,
            alreadyRecorded ? Math.Max(0, item.ReturnedQuantity - quantity) : item.ReturnedQuantity, quantity, currency);

    // CM7: hãng tới lấy + trừ phí vào tiền hoàn chỉ khi phí ước tính nhỏ hơn tiền hoàn; ngược lại khách chọn cửa hàng / tự gửi / trả trước phần chênh
    public static bool CarrierDeductionCovers(decimal quote, decimal productRefund) => quote < productRefund;

    // Phần khách phải trả thêm trước khi mua nhãn (giá nhãn thật vượt tiền hoàn)
    public static decimal DifferenceToPay(decimal labelCost, decimal productRefund) => Math.Max(0m, labelCost - productRefund);

    // Điều chỉnh tiền hoàn: khách chịu đúng phí nhãn thật. Dương = trừ (phí chưa trả riêng, tối đa bằng tiền hàng, shop không bù);
    // âm = khách đã trả trước nhiều hơn phí nhãn thật (giá lúc mua < giá báo) → cộng lại phần trả dư vào tiền hoàn
    public static decimal Deduction(decimal labelCost, decimal paidSeparately, decimal productRefund) =>
        Math.Min(productRefund, labelCost - paidSeparately) is var d && d < 0m ? Math.Max(d, -paidSeparately) : d;

    public static string CarrierNotCoveredMessage(decimal quote, decimal productRefund, string currency) =>
        $"Phí gửi trả ước tính {quote:N0} {currency} không nhỏ hơn tiền hoàn {productRefund:N0} {currency}. " +
        "Bạn có thể mang hàng tới cửa hàng (không mất phí), tự gửi bằng đơn vị vận chuyển khác, hoặc chọn trả trước phần chênh lệch.";
}
