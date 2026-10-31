using Microsoft.EntityFrameworkCore;

// VX8d (design/seller-verification.md §9, user duyệt 2026-10-31): báo cáo đối soát doanh thu — tách gộp, giảm giá theo loại, doanh thu sau bán,
// hoàn tiền theo lý do, thuần (cùng công thức overview), đơn hủy (đã trả / chưa trả), và các điều chỉnh do module cung cấp (POS: hủy món trước
// thanh toán, giảm tay, lệch két, chi / nộp két) — để không khoản nào "biến mất" khỏi số liệu.

// Điểm mở rộng: module (POS…) góp các dòng điều chỉnh theo kỳ / phạm vi. Không có module → không có dòng.
public sealed record RevenueAdjustmentLine(string Code, string Label, int Count, decimal Amount, string Kind);

public static class RevenueAdjustmentKinds
{
    public const string Discount = "discount";   // giảm doanh thu đã có trong số gộp (vd. giảm tay) — chỉ để tách loại
    public const string Void = "void";           // hủy trước khi có tiền — không phải doanh thu, dấu hiệu cần theo dõi
    public const string Cash = "cash";           // tiền két không phải doanh thu (chi / nộp, lệch cuối ca)
    public const string Correction = "correction";
}

public interface IRevenueAdjustmentSource
{
    Task<IReadOnlyList<RevenueAdjustmentLine>> LinesAsync(DateTime fromUtc, DateTime toUtcExclusive, SalesChannel? channel, int? storeId,
        CancellationToken ct = default);
}

public class RevenueBreakdownDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string Currency { get; set; } = "";
    public int PaidOrders { get; set; }
    // Tiền vào của đơn (theo lúc trả) — cùng số "doanh thu gộp" của overview
    public decimal GrossSales { get; set; }
    // Giảm giá của các đơn đã trả trong kỳ (đã trừ trong số gộp): khuyến mại / voucher, điểm, giảm tay
    public decimal PromotionDiscounts { get; set; }
    public decimal LoyaltyDiscounts { get; set; }
    public decimal ManualDiscounts { get; set; }
    public decimal AfterSaleRevenue { get; set; }
    public List<RevenueBreakdownLineDto> AfterSaleByPurpose { get; set; } = [];
    public decimal Refunds { get; set; }
    public List<RevenueBreakdownLineDto> RefundsByReason { get; set; } = [];
    // = gộp + sau bán − hoàn (như overview)
    public decimal NetRevenue { get; set; }
    // Đơn chuyển sang Hủy trong kỳ: đã có tiền (tiền ra qua hoàn) / chưa có tiền
    public int CancelledPaidOrders { get; set; }
    public decimal CancelledPaidValue { get; set; }
    public int CancelledUnpaidOrders { get; set; }
    public decimal CancelledUnpaidValue { get; set; }
    public List<RevenueBreakdownLineDto> Adjustments { get; set; } = [];
}

public class RevenueBreakdownLineDto
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Kind { get; set; }
    public int Count { get; set; }
    public decimal Amount { get; set; }
}

public partial class StatisticsService
{
    public async Task<RevenueBreakdownDto> GetRevenueBreakdownAsync(StatisticsQueryDto query, CancellationToken cancellationToken = default)
    {
        var period = Period(query);
        // Cộng trong bộ nhớ: SQLite không SUM được decimal; số dòng giới hạn bởi khoảng thời gian
        var paid = await OrderPaymentsIn(period, query)
            .Select(x => new { x.Amount, x.Orders.DiscountAmount, x.Orders.LoyaltyDiscountAmount }).ToListAsync(cancellationToken);
        var afterSale = await AfterSalePaymentsIn(period, query).Select(x => new { x.Purpose, x.Amount }).ToListAsync(cancellationToken);
        var refunds = await RefundsCompletedIn(period, query).Select(x => new { x.Reason, x.Amount }).ToListAsync(cancellationToken);
        // Đơn hủy trong kỳ: lần chuyển sang Hủy ghi trong nhật ký đơn (VX8b); dữ liệu trước nhật ký → theo lúc cập nhật cuối
        var auditedCancels = db.Set<OrderAuditEntry>().Where(x => x.Field == "status" && x.After == nameof(OrderFulfillmentStatus.Cancelled)
            && x.CreatedAt >= period.FromUtc && x.CreatedAt < period.ToUtcExclusive).Select(x => x.OrderId);
        var audited = db.Set<OrderAuditEntry>().Select(x => x.OrderId);
        var cancelled = await ScopedOrders(query).Where(x => x.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled
                && (auditedCancels.Contains(x.Id) || (!audited.Contains(x.Id) && x.UpdatedAt >= period.FromUtc && x.UpdatedAt < period.ToUtcExclusive)))
            .Select(x => new { x.TotalAmount, x.PaymentStatus }).ToListAsync(cancellationToken);
        var adjustments = new List<RevenueAdjustmentLine>();
        foreach (var source in adjustmentSources)
            adjustments.AddRange(await source.LinesAsync(period.FromUtc, period.ToUtcExclusive, query.SalesChannel, query.StoreId, cancellationToken));

        var manual = adjustments.Where(x => x.Code == "pos.manualDiscount").Sum(x => x.Amount);
        var gross = paid.Sum(x => x.Amount);
        var afterSaleTotal = afterSale.Sum(x => x.Amount);
        var refundTotal = refunds.Sum(x => x.Amount);
        var hadMoney = new[] { PaymentStatus.Paid, PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded };
        return new RevenueBreakdownDto
        {
            From = period.From, To = period.To, Currency = Currency,
            PaidOrders = paid.Count, GrossSales = gross,
            PromotionDiscounts = Math.Max(0m, paid.Sum(x => x.DiscountAmount) - manual), LoyaltyDiscounts = paid.Sum(x => x.LoyaltyDiscountAmount),
            ManualDiscounts = manual,
            AfterSaleRevenue = afterSaleTotal,
            AfterSaleByPurpose = afterSale.GroupBy(x => x.Purpose).OrderBy(g => g.Key)
                .Select(g => new RevenueBreakdownLineDto { Code = g.Key.ToString(), Label = g.Key.ToString(), Count = g.Count(), Amount = g.Sum(x => x.Amount) }).ToList(),
            Refunds = refundTotal,
            RefundsByReason = refunds.GroupBy(x => x.Reason).OrderBy(g => g.Key)
                .Select(g => new RevenueBreakdownLineDto { Code = g.Key.ToString(), Label = g.Key.ToString(), Count = g.Count(), Amount = g.Sum(x => x.Amount) }).ToList(),
            NetRevenue = gross + afterSaleTotal - refundTotal,
            CancelledPaidOrders = cancelled.Count(x => hadMoney.Contains(x.PaymentStatus)),
            CancelledPaidValue = cancelled.Where(x => hadMoney.Contains(x.PaymentStatus)).Sum(x => x.TotalAmount),
            CancelledUnpaidOrders = cancelled.Count(x => !hadMoney.Contains(x.PaymentStatus)),
            CancelledUnpaidValue = cancelled.Where(x => !hadMoney.Contains(x.PaymentStatus)).Sum(x => x.TotalAmount),
            Adjustments = adjustments.Select(x => new RevenueBreakdownLineDto { Code = x.Code, Label = x.Label, Kind = x.Kind, Count = x.Count, Amount = x.Amount }).ToList()
        };
    }
}
