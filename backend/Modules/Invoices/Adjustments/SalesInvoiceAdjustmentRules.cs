// Luật thuần của hóa đơn điều chỉnh (E5): dòng điều chỉnh từ khoản hoàn, mã tham chiếu, khi nào chuyển tay, khi nào nhắc
public static class SalesInvoiceAdjustmentRules
{
    public static string RefundReference(string invoiceReference, int refundId) => $"{invoiceReference}-ADJ-R{refundId}";

    public static string ReplacementReference(string invoiceReference, int sequence) => $"{invoiceReference}-REP-{sequence}";

    // Dòng điều chỉnh giảm theo khoản hoàn (tiền âm). Thuế suất lấy từ dòng gốc cùng hàng (snapshot của hóa đơn gốc),
    // không có thì thuế suất chung / mặc định. Hoàn hết tiền hàng → đảo mọi dòng hàng gốc.
    public static List<SalesInvoiceLine> RefundLines(
        IReadOnlyList<SalesInvoiceLine> original, string? itemName, string? itemSku, int? quantity,
        decimal productAmount, decimal shippingAmount, decimal otherAmount, TaxRate fallback, int decimals)
    {
        var lines = new List<SalesInvoiceLine>();
        var productLines = original.Where(x => x.Name != SalesInvoiceRules.ShippingLineName).ToList();
        if (productAmount > 0)
        {
            if (itemName == null && productAmount >= productLines.Sum(x => x.Amount))
                lines.AddRange(productLines.Select(x => Negative(x.Name, x.Sku, x.Quantity, x.Amount, RateOf(x), decimals)));
            else
            {
                var source = original.FirstOrDefault(x => x.Sku == itemSku && x.Name == itemName)
                             ?? original.FirstOrDefault(x => itemSku != null && x.Sku == itemSku);
                lines.Add(Negative(itemName ?? "Điều chỉnh giảm tiền hàng", itemSku, quantity ?? 1, productAmount,
                    source != null ? RateOf(source) : fallback, decimals));
            }
        }
        if (shippingAmount > 0)
        {
            var shipping = original.FirstOrDefault(x => x.Name == SalesInvoiceRules.ShippingLineName);
            lines.Add(Negative(SalesInvoiceRules.ShippingLineName, null, 1, shippingAmount, shipping != null ? RateOf(shipping) : fallback, decimals));
        }
        if (otherAmount > 0)
            lines.Add(Negative("Điều chỉnh giảm khác", null, 1, otherAmount, fallback, decimals));
        return lines;
    }

    // Lỗi dữ liệu / hết lượt thử / nhà cung cấp không hỗ trợ điều chỉnh qua API → kế toán làm tay
    public static bool GoesManual(bool rejected, int attempts, int maxAttempts, bool providerSupportsAdjustments) =>
        !providerSupportsAdjustments || rejected || attempts >= Math.Max(1, maxAttempts);

    // Nhắc lại việc làm tay mỗi N giờ (0 = không nhắc) tính từ lần nhắc trước / lúc chuyển tay
    public static bool ReminderDue(SalesInvoiceAdjustment x, DateTime now, int reminderHours) =>
        reminderHours > 0 && x.Status == SalesInvoiceAdjustmentStatus.ManualRequired &&
        (x.LastRemindedAt ?? x.ManualRequiredAt) is { } from && from.AddHours(reminderHours) <= now;

    private static TaxRate RateOf(SalesInvoiceLine line) => new(line.VatRatePercent, line.NotSubjectToVat, line.TaxCode);

    private static SalesInvoiceLine Negative(string name, string? sku, int quantity, decimal amount, TaxRate rate, int decimals)
    {
        var split = SalesInvoiceRules.SplitVat(amount, rate.RatePercent, decimals);
        return new SalesInvoiceLine(name, sku, -quantity, -amount, false, rate.RatePercent, rate.NotSubjectToVat, -split.BeforeTax, -split.Tax, rate.Code);
    }
}
