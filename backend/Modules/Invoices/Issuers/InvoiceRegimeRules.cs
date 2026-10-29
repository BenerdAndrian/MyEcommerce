// E2 (user 2026-10-27): không phải shop nào cũng được chọn mọi cách lập — tùy diện pháp lý. Bảng luật THUẦN, có phiên bản
// theo ngày hiệu lực: luật đổi = thêm một phiên bản (không sửa service); hồ sơ / hóa đơn lưu phiên bản đã áp.
// ⚠️ Nội dung phiên bản dưới đây tổng hợp từ nguồn thứ cấp (NĐ 70/2025 sửa NĐ 123/2020, TT 32/2025), CHƯA đối chiếu văn
// bản gốc: kế toán / luật sư của shop phải duyệt trước khi dùng thật (design/einvoice.md §6).
public sealed record InvoiceRegime(LegalEntityType EntityType, bool SellsDirectlyToConsumers, bool AnnualRevenueAtLeastOneBillion, TaxMethod TaxMethod);

public sealed record InvoiceRegimeDecision(string RuleVersion, InvoiceKind? RequiredKind, IReadOnlySet<IssueTiming> AllowedTimings, string Basis);

public static class InvoiceRegimeRules
{
    private sealed record RuleVersion(string Version, DateTime EffectiveFrom, Func<InvoiceRegime, bool, InvoiceRegimeDecision> Decide);

    // Mới nhất trước
    private static readonly RuleVersion[] Versions =
    [
        new("2025-06-01", new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc), Decide20250601)
    ];

    // forStore = hồ sơ của cửa hàng (bán trực tiếp tại quầy); false = hồ sơ mặc định (đơn online, giao hàng)
    public static InvoiceRegimeDecision Evaluate(InvoiceRegime regime, bool forStore, DateTime at) =>
        (Versions.FirstOrDefault(x => x.EffectiveFrom <= at) ?? Versions[^1]).Decide(regime, forStore);

    // Lưu hồ sơ: lựa chọn trái bảng luật → 400 kèm lý do
    public static InvoiceRegimeDecision EnsureAllowed(InvoiceRegime regime, bool forStore, InvoiceKind kind, IssueTiming timing, DateTime at)
    {
        var decision = Evaluate(regime, forStore, at);
        if (decision.RequiredKind is { } required && kind != required)
            throw new BadRequestException($"Diện này bắt buộc {KindName(required)} ({decision.Basis}).");
        if (!decision.AllowedTimings.Contains(timing))
            throw new BadRequestException($"Cách lập '{TimingName(timing)}' không được phép cho diện này; được phép: " +
                                          $"{string.Join(", ", decision.AllowedTimings.Select(TimingName))}.");
        return decision;
    }

    private static InvoiceRegimeDecision Decide20250601(InvoiceRegime regime, bool forStore)
    {
        // Hàng hóa: lập khi chuyển quyền sở hữu → giao hàng (online) / ngay khi bán (tại quầy). Lập khi khách yêu cầu và gộp
        // cuối ngày chỉ trong trường hợp luật cho phép → chưa mở ở phiên bản này (kế toán duyệt rồi thêm phiên bản mới).
        var timings = forStore
            ? new HashSet<IssueTiming> { IssueTiming.AtSale, IssueTiming.OnDelivery }
            : new HashSet<IssueTiming> { IssueTiming.OnDelivery };

        // Bắt buộc hóa đơn máy tính tiền khi bán trực tiếp tại quầy: hộ kinh doanh doanh thu ≥ 1 tỷ / năm, hoặc doanh nghiệp
        // bán trực tiếp cho người tiêu dùng (bán lẻ, ăn uống, nhà hàng, khách sạn, dịch vụ cá nhân…)
        var cashRegister = forStore &&
            (regime.EntityType == LegalEntityType.HouseholdBusiness && regime.AnnualRevenueAtLeastOneBillion ||
             regime.EntityType == LegalEntityType.Enterprise && regime.SellsDirectlyToConsumers);

        return new InvoiceRegimeDecision("2025-06-01", cashRegister ? InvoiceKind.CashRegister : null, timings,
            cashRegister ? "bán trực tiếp tại quầy thuộc diện hóa đơn khởi tạo từ máy tính tiền (NĐ 70/2025)" : "hóa đơn điện tử thường");
    }

    private static string KindName(InvoiceKind kind) => kind == InvoiceKind.CashRegister ? "hóa đơn khởi tạo từ máy tính tiền" : "hóa đơn điện tử thường";

    private static string TimingName(IssueTiming timing) => timing switch
    {
        IssueTiming.OnDelivery => "khi giao hàng",
        IssueTiming.AtSale => "ngay khi bán",
        IssueTiming.OnCustomerRequest => "khi khách yêu cầu",
        _ => "gộp cuối ngày"
    };
}

// Lúc nào tạo hóa đơn cho một đơn (một chỗ): sự kiện xảy ra × cách lập của hồ sơ áp cho đơn đó
public enum InvoiceTrigger
{
    // Đơn chuyển sang Delivered (hoặc sau) — đơn giao hàng
    OrderDelivered,
    // Đơn tại quầy vừa thanh toán xong (khách cầm hàng ngay)
    CounterSaleCompleted
}

public static class InvoiceIssuePolicy
{
    public static bool CreatesOn(InvoiceTrigger trigger, IssueTiming timing) => trigger switch
    {
        // ✏️ s15v O3-1: "ngay khi bán" của hồ sơ cửa hàng = lúc khách nhận hàng tại quầy; đơn chờ khách nhận sau → lập lúc giao
        // (AtSale chỉ có ở hồ sơ cửa hàng, InvoiceRegimeRules.Decide*)
        InvoiceTrigger.OrderDelivered => timing is IssueTiming.OnDelivery or IssueTiming.AtSale,
        // Đơn tại quầy giao ngay lúc bán: "khi giao" và "ngay khi bán" trùng thời điểm
        InvoiceTrigger.CounterSaleCompleted => timing is IssueTiming.AtSale or IssueTiming.OnDelivery,
        _ => false
    };
}
