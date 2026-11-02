using ef;
using es;
using Microsoft.EntityFrameworkCore;

// Sự thật nghiệp vụ của một yêu cầu after-sale tại thời điểm hỏi (đọc mới từ DB), đủ để quyết định từng khoản thu còn hiệu lực không
public sealed record AfterSaleChargeFacts
{
    public AfterSaleRequestStatus RequestStatus { get; init; }
    public AfterSaleType Type { get; init; }
    public InspectionStatus Inspection { get; init; }
    public bool CustomerPaysReturnShipping { get; init; }
    public bool CustomerPaysReplacementShipping { get; init; }
    public bool ReturnOnItsWay { get; init; }
    public bool ReturnLabelHeld { get; init; }
    public bool ReplacementCreated { get; init; }
    public bool SendBackCreated { get; init; }
    public bool PriceGapProcessed { get; init; }
    public decimal? PriceGapAmount { get; init; }
    public decimal? SendBackShippingAmount { get; init; }
    public decimal? ReturnShippingDifferenceAmount { get; init; }
    public decimal? ExchangeChargeAmount { get; init; }
    // Dòng chi tiết của chính khoản đang xét (AfterSaleChargeLine): tổng tiền + vận đơn của phần bù đã có nhãn chưa
    public decimal ChargeLinesTotal { get; init; }
    public bool TopUpLabelBought { get; init; }
}

// Một luật một chỗ: khoản thu after-sale còn được thu không, RIÊNG theo từng loại khoản — đúng trạng thái nghiệp vụ và đúng số tiền đã chốt.
// Dùng khi mở link, khi cổng báo đã thu tiền và khi dọn khoản hết hiệu lực. Thêm loại khoản mới = thêm một nhánh ở đây;
// loại chưa có luật thì không thu được (fail closed; AfterSaleChargeObligationRulesTests kiểm mọi giá trị PaymentPurpose).
public static class AfterSaleChargeObligationRules
{
    // null = còn hiệu lực; khác null = lý do (hiện cho khách khi mở link, ghi log khi tiền về)
    public static string? WhyNotCollectible(PaymentPurpose purpose, decimal amount, AfterSaleChargeFacts facts) => purpose switch
    {
        PaymentPurpose.AfterSaleReturnShippingDifference => ReturnShippingDifference(amount, facts),
        PaymentPurpose.AfterSaleShipping => SendBackShipping(amount, facts),
        PaymentPurpose.AfterSalePriceGap => PriceGap(amount, facts),
        PaymentPurpose.AfterSaleExchangeCharge => ExchangeCharge(amount, facts),
        PaymentPurpose.AfterSaleReplacementShipping => ReplacementTopUp(amount, facts),
        _ => "Khoản thu này không thanh toán được cho yêu cầu after-sale."
    };

    // Trả trước phí gửi trả: chỉ trước khi hàng đi và trước khi có nhãn (nhãn đã có nghĩa là không còn cần khoản này)
    private static string? ReturnShippingDifference(decimal amount, AfterSaleChargeFacts f) =>
        RequestOpen(f)
        ?? (!f.CustomerPaysReturnShipping ? "Khách không chịu phí gửi trả của yêu cầu này." : null)
        ?? (f.Inspection != InspectionStatus.Pending || f.ReturnOnItsWay ? "Hàng trả đã được gửi đi, không còn thu phí gửi trả." : null)
        ?? (f.ReturnLabelHeld ? "Nhãn gửi trả đã được mua, không còn thu khoản này." : null)
        ?? AmountLocked(amount, f.ReturnShippingDifferenceAmount);

    // Phí nhận lại hàng không đạt kiểm định: chỉ khi kiểm định không đạt và hàng chưa gửi lại
    private static string? SendBackShipping(decimal amount, AfterSaleChargeFacts f) =>
        RequestOpen(f)
        ?? (f.Inspection != InspectionStatus.Rejected ? "Hàng không ở trạng thái không đạt kiểm định." : null)
        ?? (f.SendBackCreated ? "Hàng đã được gửi lại, không còn thu khoản này." : null)
        ?? AmountLocked(amount, f.SendBackShippingAmount);

    // Chênh lệch đổi hàng: chốt lúc kiểm định đạt, thu trước khi xử lý hàng đổi
    private static string? PriceGap(decimal amount, AfterSaleChargeFacts f) =>
        RequestOpen(f)
        ?? ExchangeInspected(f)
        ?? (f.PriceGapProcessed || f.ReplacementCreated ? "Chênh lệch đổi hàng đã được xử lý." : null)
        ?? AmountLocked(amount, f.PriceGapAmount);

    // Khoản thu gộp (chênh lệch + phí gửi hàng đổi): thu trước khi tạo vận đơn hàng đổi; số tiền = tổng các dòng = số đã báo khách
    private static string? ExchangeCharge(decimal amount, AfterSaleChargeFacts f) =>
        RequestOpen(f)
        ?? ExchangeInspected(f)
        ?? (!f.CustomerPaysReplacementShipping ? "Khách không chịu phí gửi hàng đổi của yêu cầu này." : null)
        ?? (f.ReplacementCreated ? "Hàng đổi đã được tạo vận đơn, không còn thu khoản này." : null)
        ?? AmountLocked(amount, f.ExchangeChargeAmount)
        ?? AmountLocked(amount, f.ChargeLinesTotal);

    // Phần bù phí gửi hàng đổi: thu trước khi mua nhãn của đúng vận đơn đó
    private static string? ReplacementTopUp(decimal amount, AfterSaleChargeFacts f) =>
        RequestOpen(f)
        ?? ExchangeInspected(f)
        ?? (f.TopUpLabelBought ? "Nhãn của vận đơn đã được mua, không còn thu phần bù." : null)
        ?? AmountLocked(amount, f.ChargeLinesTotal);

    private static string? RequestOpen(AfterSaleChargeFacts f) =>
        f.RequestStatus == AfterSaleRequestStatus.Approved ? null : "Yêu cầu after-sale đã đóng, không còn khoản cần thanh toán.";

    private static string? ExchangeInspected(AfterSaleChargeFacts f) =>
        f.Type == AfterSaleType.Exchange && f.Inspection == InspectionStatus.Approved ? null : "Yêu cầu chưa ở bước thu tiền đổi hàng.";

    private static string? AmountLocked(decimal amount, decimal? locked) =>
        locked == amount ? null : "Số tiền của khoản thu không khớp số đã chốt, cần báo lại.";
}

// Đọc sự thật mới nhất rồi áp luật; dọn khoản Pending đã hết hiệu lực (Pending → Cancelled qua concurrency token của Payment:
// khoản Paid / IPN đang ghi thì một bên thua, không ai ghi đè)
public sealed class AfterSaleChargeObligations(StoreDbContext db) : IAfterSalePaymentPolicy
{
    public async Task<string?> WhyNotCollectibleAsync(Payment payment, CancellationToken cancellationToken)
    {
        if (payment.AfterSaleId is not { } afterSaleId)
            return null;

        var facts = await LoadFactsAsync(afterSaleId, payment.Id, cancellationToken);
        return facts == null
            ? "Không tìm thấy yêu cầu after-sale của khoản thu."
            : AfterSaleChargeObligationRules.WhyNotCollectible(payment.Purpose, payment.Amount, facts);
    }

    // Caller SaveChanges (token trên Payment phát hiện IPN ghi cùng lúc)
    public async Task ReleaseUncollectibleAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        var pending = await db.Set<Payment>().AsTracking()
            .Where(x => x.AfterSaleId == afterSaleId && x.PaymentStatus == PaymentStatus.Pending)
            .ToListAsync(cancellationToken);

        foreach (var payment in pending)
        {
            if (await WhyNotCollectibleAsync(payment, cancellationToken) != null)
                payment.PaymentStatus = PaymentStatus.Cancelled;
        }
    }

    private async Task<AfterSaleChargeFacts?> LoadFactsAsync(int afterSaleId, int paymentId, CancellationToken cancellationToken)
    {
        var request = await db.Set<AfterSales>().AsNoTracking().Where(x => x.Id == afterSaleId)
            .Select(x => new
            {
                x.AfterSaleRequestStatus, x.AfterSaleType, x.InspectionStatus, x.CustomerPaysReturnShipping, x.CustomerPaysReplacementShipping,
                x.ReturnHandedOverAt, x.ReturnReceivedAt, x.IsPriceGapProcessed, x.PriceGapAmount, x.SendBackShippingAmount,
                x.ReturnShippingDifferenceAmount, x.ExchangeChargeAmount
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (request == null)
            return null;

        var shipments = await db.Set<OrderWarehouseShipment>().AsNoTracking().Where(x => x.AftersaleId == afterSaleId)
            .Select(x => new { x.Id, x.AfterSalePurpose, x.LabelPurchaseStatus })
            .ToListAsync(cancellationToken);
        var lines = await db.Set<AfterSaleChargeLine>().AsNoTracking().Where(x => x.PaymentId == paymentId)
            .Select(x => new { x.Amount, x.ShipmentId })
            .ToListAsync(cancellationToken);
        var topUpShipments = lines.Where(x => x.ShipmentId != null).Select(x => x.ShipmentId!.Value).ToHashSet();

        return new AfterSaleChargeFacts
        {
            RequestStatus = request.AfterSaleRequestStatus,
            Type = request.AfterSaleType,
            Inspection = request.InspectionStatus,
            CustomerPaysReturnShipping = request.CustomerPaysReturnShipping,
            CustomerPaysReplacementShipping = request.CustomerPaysReplacementShipping,
            ReturnOnItsWay = request.ReturnHandedOverAt != null || request.ReturnReceivedAt != null,
            ReturnLabelHeld = ReturnShippingPrepaymentRules.LabelStillValid(
                shipments.Where(x => x.AfterSalePurpose == AfterSaleShipmentPurpose.Return).Select(x => x.LabelPurchaseStatus)),
            ReplacementCreated = shipments.Any(x => x.AfterSalePurpose == AfterSaleShipmentPurpose.Replacement),
            SendBackCreated = shipments.Any(x => x.AfterSalePurpose == AfterSaleShipmentPurpose.SendBack),
            PriceGapProcessed = request.IsPriceGapProcessed,
            PriceGapAmount = request.PriceGapAmount,
            SendBackShippingAmount = request.SendBackShippingAmount,
            ReturnShippingDifferenceAmount = request.ReturnShippingDifferenceAmount,
            ExchangeChargeAmount = request.ExchangeChargeAmount,
            ChargeLinesTotal = lines.Sum(x => x.Amount),
            TopUpLabelBought = shipments.Any(x => topUpShipments.Contains(x.Id) && x.LabelPurchaseStatus.HoldsCarrierLabel())
        };
    }
}

// Yêu cầu đổi trạng thái (hoàn tất, từ chối, hủy...) → dọn các khoản Pending không còn hiệu lực (outbox, at-least-once, idempotent)
public sealed class ReleaseUncollectibleChargesHandler(AfterSaleChargeObligations obligations, IUnitOfWork unitOfWork) : IDomainEventHandler<AfterSaleStatusChanged>
{
    public async Task HandleAsync(AfterSaleStatusChanged domainEvent, CancellationToken cancellationToken)
    {
        await obligations.ReleaseUncollectibleAsync(domainEvent.AfterSaleId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
