// Luật thuần của PO (P1): tiền, chia phần nhận hàng, trạng thái. Không I/O → unit test trực tiếp.
public static class PurchaseOrderRules
{
    public sealed record LineMoney(decimal LineTotal, decimal Tax);

    // Thành tiền dòng = SL × đơn giá − chiết khấu (≥ 0); thuế = thành tiền × %VAT, làm tròn theo tiền tệ
    public static LineMoney LineAmounts(int quantity, decimal unitPrice, decimal discount, decimal taxRate, string currency)
    {
        var decimals = CurrencyPrecision.GetDecimals(currency);
        var total = Math.Round(Math.Max(quantity * unitPrice - discount, 0m), decimals, MidpointRounding.AwayFromZero);
        var tax = Math.Round(total * taxRate / 100m, decimals, MidpointRounding.AwayFromZero);
        return new LineMoney(total, tax);
    }

    // s15v 1e-1: số lượng × đơn giá dùng để tính tiền — theo đơn vị mua khi dòng đặt theo đơn vị mua (không lệch do chia hệ số)
    public static (int Quantity, decimal UnitPrice) Priced(PurchaseOrderLine line) =>
        line.PurchaseQty is { } quantity && line.PurchaseUnitPrice is { } price ? (quantity, price) : (line.OrderedQty, line.UnitPrice);

    public static LineMoney LineAmounts(PurchaseOrderLine line, string currency)
    {
        var (quantity, price) = Priced(line);
        return LineAmounts(quantity, price, line.DiscountAmount, line.TaxRate, currency);
    }

    public sealed record Totals(decimal SubTotal, decimal DiscountTotal, decimal TaxTotal, decimal GrandTotal);

    public static Totals OrderTotals(IEnumerable<PurchaseOrderLine> lines, decimal otherCosts, string currency)
    {
        decimal sub = 0, discount = 0, tax = 0;
        foreach (var line in lines)
        {
            var money = LineAmounts(line, currency);
            var (quantity, price) = Priced(line);
            sub += quantity * price;
            discount += line.DiscountAmount;
            tax += money.Tax;
        }

        return new Totals(sub, discount, tax, Math.Max(sub - discount, 0m) + tax + otherCosts);
    }

    public sealed record ReceiptSplit(int Accepted, int Excess);

    // Hàng đạt = giao − loại; phần trong số còn được nhận vào kho ngay, phần vượt chờ duyệt (quyết định 3)
    public static ReceiptSplit SplitDelivery(int orderedQty, int receivedQty, int deliveredQty, int rejectedQty)
    {
        if (deliveredQty < 0 || rejectedQty < 0 || rejectedQty > deliveredQty)
            throw new BadRequestException("Số lượng giao / loại không hợp lệ (loại không được lớn hơn giao).");

        var good = deliveredQty - rejectedQty;
        var remaining = Math.Max(orderedQty - receivedQty, 0);
        var accepted = Math.Min(good, remaining);
        return new ReceiptSplit(accepted, good - accepted);
    }

    // Trạng thái sau khi nhận: đủ mọi dòng → Received, có nhận → PartiallyReceived
    public static PurchaseOrderStatus StatusAfterReceipt(IEnumerable<PurchaseOrderLine> lines)
    {
        var list = lines.ToList();
        if (list.All(x => x.ReceivedQty >= x.OrderedQty))
            return PurchaseOrderStatus.Received;
        return list.Any(x => x.ReceivedQty > 0) ? PurchaseOrderStatus.PartiallyReceived : PurchaseOrderStatus.Issued;
    }

    // P2: giá nhập 1 đơn vị = (thành tiền dòng sau chiết khấu + phần chi phí khác phân bổ theo giá trị dòng) / số đặt.
    // Không gồm VAT (khấu trừ được với doanh nghiệp kê khai — kế toán xác nhận cho hộ khoán).
    public static decimal LandedUnitCost(PurchaseOrder po, PurchaseOrderLine line)
    {
        if (line.OrderedQty <= 0)
            return 0m;
        var linesTotal = po.Lines.Sum(x => x.LineTotal);
        var allocated = linesTotal > 0 ? po.OtherCosts * line.LineTotal / linesTotal : 0m;
        return Math.Round((line.LineTotal + allocated) / line.OrderedQty, InventoryCostRules.CostDecimals, MidpointRounding.AwayFromZero);
    }

    public sealed record PaymentSummary(decimal AmountPaid, decimal ReceivedValue, decimal AmountDue, decimal PayableBalance, PartnerPaymentState State);

    // P3a. Giá trị hàng đã nhận = Σ đã nhận × đơn giá thực (sau chiết khấu, gồm VAT) + chi phí khác (khi đã nhận hàng).
    // Phải trả: PO đã xong (nhận đủ / đóng thiếu) = giá trị đã nhận; còn mở = tổng PO. Công nợ = giá trị đã nhận − đã trả
    // (âm = đã ứng trước cho đối tác).
    public static PaymentSummary Payments(PurchaseOrder po, IEnumerable<PartnerPayment> payments)
    {
        var decimals = CurrencyPrecision.GetDecimals(po.Currency);
        var paid = payments.Where(x => x.VoidedAt == null)
            .Sum(x => x.Kind == PartnerPaymentKind.Refund ? -x.Amount : x.Amount);

        var received = po.Lines.Sum(line =>
        {
            if (line.ReceivedQty <= 0 || line.OrderedQty <= 0)
                return 0m;
            var money = LineAmounts(line, po.Currency);
            return (money.LineTotal + money.Tax) * line.ReceivedQty / line.OrderedQty;
        });
        if (po.Lines.Any(x => x.ReceivedQty > 0))
            received += po.OtherCosts;
        received = Math.Round(received, decimals, MidpointRounding.AwayFromZero);

        var finished = po.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort;
        var due = finished ? received : po.GrandTotal;

        var state = paid <= 0 ? PartnerPaymentState.Unpaid
            : paid > due ? PartnerPaymentState.Overpaid
            : paid == due ? PartnerPaymentState.Paid
            : received == 0 ? PartnerPaymentState.DepositPaid
            : PartnerPaymentState.PartiallyPaid;

        return new PaymentSummary(paid, received, due, received - paid, state);
    }

    public static bool IsOpenForReceiving(PurchaseOrderStatus status) =>
        status is PurchaseOrderStatus.Issued or PurchaseOrderStatus.PartiallyReceived;

    // P4: mã quét → dòng PO. Khớp variant đã tra được từ mã (mã chính / mã phụ / SKU — VariantLookupService) hoặc
    // mã hàng của đối tác trên dòng PO. Không khớp / khớp nhiều dòng → BadRequest (nhập theo dòng thay vì đoán)
    public static PurchaseOrderLine LineForCode(IEnumerable<PurchaseOrderLine> lines, string? code, int? resolvedVariantId)
    {
        var normalized = BarcodeRules.Normalize(code) ?? throw new BadRequestException("Dòng phiếu nhập cần id dòng PO hoặc mã quét.");
        var matches = lines.Where(x =>
                x.ProductVariantId == resolvedVariantId ||
                string.Equals(x.SupplierSku?.Trim(), normalized, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new BadRequestException($"Mã {normalized} không có trong PO này (sai hàng hoặc chưa đặt)."),
            _ => throw new BadRequestException($"Mã {normalized} khớp nhiều dòng PO, chọn dòng cụ thể.")
        };
    }
}
