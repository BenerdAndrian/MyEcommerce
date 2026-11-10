using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Luật 65 (user 2026-11-05): khoản thanh toán online "kẹt" — cổng trả lời không đáng tin nhiều lần, đã đánh dấu cần xem xét —
// Admin đóng tay sau khi tự kiểm trên cổng merchant:
//  • Chưa thanh toán (bắt buộc lý do): đơn → hủy như hết hạn (OrderService, nhả hàng); khoản đổi / trả → giao dịch chờ thành
//    Failed, khoản vẫn chờ để khách tạo link mới. Tiền về muộn sau đó → luồng có sẵn tạo nghĩa vụ hoàn.
//  • Đã thanh toán (mã giao dịch của cổng + số tiền khớp đúng giao dịch): ghi nhận như callback thành công (IOnlinePaymentService).
// Mỗi lần đóng ghi một dòng nhật ký BẤT BIẾN (ai, lúc nào, lý do, trước / sau) cùng transaction với thay đổi; đơn còn có nhật ký đơn.

public enum PaymentManualOutcome
{
    NotPaid = 0,
    Paid = 1
}

public class PaymentManualResolution : Entity
{
    public int PaymentId { get; set; }
    public int OrderId { get; set; }
    public int? AfterSaleId { get; set; }
    public PaymentManualOutcome Outcome { get; set; }
    // Đã thanh toán: giao dịch của ta (TxnRef) + mã giao dịch của cổng + số tiền Admin đối chiếu
    public int? TransactionId { get; set; }
    public string? ProviderTransactionNo { get; set; }
    public decimal? Amount { get; set; }
    public string Reason { get; set; } = "";
    // Trạng thái khoản trước / sau (PaymentStatus) để truy vết
    public PaymentStatus StatusBefore { get; set; }
    public PaymentStatus StatusAfter { get; set; }
    public int ActorUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PaymentManualResolutionConfiguration : IEntityTypeConfiguration<PaymentManualResolution>
{
    public void Configure(EntityTypeBuilder<PaymentManualResolution> b)
    {
        b.ToTable("PaymentManualResolutions");
        b.Property(x => x.ProviderTransactionNo).HasMaxLength(PaymentManualRules.MaxProviderNo);
        b.Property(x => x.Reason).HasMaxLength(PaymentManualRules.MaxReason).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => x.PaymentId);
    }
}

public static class PaymentManualRules
{
    public const int MinReason = 10;
    public const int MaxReason = 500;
    public const int MaxProviderNo = 100;

    // Chỉ khoản online còn chờ mà đối soát đã đánh dấu cần xem xét (đã thử đủ số lần mà cổng không trả lời chắc chắn)
    public static string? WhyNotClosable(Payment payment) =>
        payment.PaymentStatus != PaymentStatus.Pending ? "Khoản này không còn chờ thanh toán."
        : payment.ReconcileReviewRequiredAt == null ? "Chỉ đóng tay được khoản đối soát đã đánh dấu cần xem xét; hãy chạy đối soát trước."
        : null;

    public static string? ValidateReason(string? reason) =>
        string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < MinReason
            ? $"Ghi lý do (tối thiểu {MinReason} ký tự): đã kiểm gì trên cổng thanh toán."
            : reason.Trim().Length > MaxReason ? $"Lý do tối đa {MaxReason} ký tự." : null;

    // Đã thanh toán: giao dịch thuộc khoản, chưa ghi nhận, số tiền Admin thấy trên cổng khớp đúng số tiền của giao dịch
    public static string? ValidatePaid(PaymentTransaction? transaction, int paymentId, string? providerTransactionNo, decimal amount)
    {
        if (transaction == null || transaction.PaymentId != paymentId)
            return "Giao dịch không thuộc khoản này.";
        if (transaction.PaymentStatus == PaymentStatus.Paid)
            return "Giao dịch này đã được ghi nhận thanh toán.";
        if (string.IsNullOrWhiteSpace(providerTransactionNo) || providerTransactionNo.Trim().Length > MaxProviderNo)
            return "Nhập mã giao dịch của cổng thanh toán.";
        if (amount != transaction.Amount)
            return $"Số tiền trên cổng phải khớp đúng số tiền giao dịch ({transaction.Amount:N0}).";
        return null;
    }
}

public class ClosePaymentNotPaidDto
{
    public string Reason { get; set; } = "";
}

public class ClosePaymentPaidDto
{
    public int TransactionId { get; set; }
    public string ProviderTransactionNo { get; set; } = "";
    public decimal Amount { get; set; }
    public string Reason { get; set; } = "";
}

public class PaymentManualResolutionDto
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public PaymentManualOutcome Outcome { get; set; }
    public int? TransactionId { get; set; }
    public string? ProviderTransactionNo { get; set; }
    public decimal? Amount { get; set; }
    public string Reason { get; set; } = "";
    public PaymentStatus StatusBefore { get; set; }
    public PaymentStatus StatusAfter { get; set; }
    public string? ActorName { get; set; }
    public DateTime CreatedAt { get; set; }
}

public interface IPaymentManualResolutionService
{
    Task<PaymentManualResolutionDto> CloseNotPaidAsync(int paymentId, ClosePaymentNotPaidDto dto, CancellationToken ct = default);
    Task<PaymentManualResolutionDto> ClosePaidAsync(int paymentId, ClosePaymentPaidDto dto, CancellationToken ct = default);
    Task<List<PaymentManualResolutionDto>> HistoryAsync(int paymentId, CancellationToken ct = default);
}

public sealed class PaymentManualResolutionService(
    StoreDbContext db,
    IUnitOfWork unitOfWork,
    IOrderService orders,
    IOnlinePaymentService onlinePayments,
    ICurrentUserService currentUser,
    OrderAuditContext orderAudit,
    TimeProvider time,
    ILogger<PaymentManualResolutionService> logger) : IPaymentManualResolutionService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PaymentManualResolutionDto> CloseNotPaidAsync(int paymentId, ClosePaymentNotPaidDto dto, CancellationToken ct = default)
    {
        if (PaymentManualRules.ValidateReason(dto.Reason) is { } reasonError)
            throw new BadRequestException(reasonError);
        var reason = dto.Reason.Trim();

        return await InTransactionAsync(paymentId, PaymentManualOutcome.NotPaid, async payment =>
        {
            if (payment.AfterSaleId == null)
            {
                // Đơn: cùng một đường hủy với hết hạn tự động (điều kiện ShouldExpire, nhả hàng, nhật ký đơn)
                if (!await orders.CloseUnpaidOrderAsNotPaidAsync(payment.OrderId, reason, ct))
                    throw new ConflictException("Đơn không còn ở trạng thái chờ thanh toán quá hạn; tải lại hàng đợi.");
            }
            else
            {
                // Khoản đổi / trả: đóng các giao dịch chờ (link cũ), khoản vẫn chờ → khách tạo link mới
                var pending = await db.Set<PaymentTransaction>().Where(x => x.PaymentId == paymentId && x.PaymentStatus == PaymentStatus.Pending).ToListAsync(ct);
                foreach (var transaction in pending)
                    transaction.PaymentStatus = PaymentStatus.Failed;
            }
            return (null, null, null);
        }, reason, ct);
    }

    public async Task<PaymentManualResolutionDto> ClosePaidAsync(int paymentId, ClosePaymentPaidDto dto, CancellationToken ct = default)
    {
        if (PaymentManualRules.ValidateReason(dto.Reason) is { } reasonError)
            throw new BadRequestException(reasonError);
        var providerNo = (dto.ProviderTransactionNo ?? "").Trim();

        return await InTransactionAsync(paymentId, PaymentManualOutcome.Paid, async payment =>
        {
            var transaction = await db.Set<PaymentTransaction>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == dto.TransactionId, ct);
            if (PaymentManualRules.ValidatePaid(transaction, paymentId, providerNo, dto.Amount) is { } paidError)
                throw new BadRequestException(paidError);
            // Nhật ký đơn (khoản của đơn đổi thanh toán của đơn): ghi ai + lý do
            orderAudit.Use($"Admin ghi nhận đã thanh toán (mã cổng {providerNo}): {dto.Reason.Trim()}");
            await onlinePayments.RecordConfirmedPaymentAsync(dto.TransactionId, providerNo);
            return (dto.TransactionId, providerNo, dto.Amount);
        }, dto.Reason.Trim(), ct);
    }

    public async Task<List<PaymentManualResolutionDto>> HistoryAsync(int paymentId, CancellationToken ct = default) =>
        await (from row in db.Set<PaymentManualResolution>().AsNoTracking()
               where row.PaymentId == paymentId
               join user in db.Users on row.ActorUserId equals user.Id into users
               from user in users.DefaultIfEmpty()
               orderby row.Id
               select new PaymentManualResolutionDto
               {
                   Id = row.Id, PaymentId = row.PaymentId, Outcome = row.Outcome, TransactionId = row.TransactionId,
                   ProviderTransactionNo = row.ProviderTransactionNo, Amount = row.Amount, Reason = row.Reason,
                   StatusBefore = row.StatusBefore, StatusAfter = row.StatusAfter,
                   ActorName = user == null ? null : user.UserName, CreatedAt = row.CreatedAt
               }).ToListAsync(ct);

    // Kiểm điều kiện → thay đổi → gỡ cờ cần xem xét → nhật ký, tất cả một transaction (lỗi → không có gì được ghi)
    private async Task<PaymentManualResolutionDto> InTransactionAsync(
        int paymentId,
        PaymentManualOutcome outcome,
        Func<Payment, Task<(int? TransactionId, string? ProviderNo, decimal? Amount)>> change,
        string reason,
        CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync();
        try
        {
            var payment = await db.Set<Payment>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == paymentId, ct)
                ?? throw new NotFoundException("Không tìm thấy khoản thanh toán.");
            if (PaymentManualRules.WhyNotClosable(payment) is { } notClosable)
                throw new ConflictException(notClosable);
            var before = payment.PaymentStatus;

            var (transactionId, providerNo, amount) = await change(payment);
            await unitOfWork.SaveChangesAsync();

            // Đọc lại sau thay đổi (service khác có thể đã ghi trên entity riêng): gỡ cờ đối soát, khoản không còn kẹt
            unitOfWork.ClearChangeTracker();
            var after = await db.Set<Payment>().SingleAsync(x => x.Id == paymentId, ct);
            after.ReconcileReviewRequiredAt = null;
            after.NextReconcileAt = null;
            after.ReconcileAttempts = 0;
            after.LastReconcileResult = outcome == PaymentManualOutcome.Paid ? "Admin ghi nhận đã thanh toán" : "Admin đóng: chưa thanh toán";

            var row = new PaymentManualResolution
            {
                PaymentId = paymentId, OrderId = payment.OrderId, AfterSaleId = payment.AfterSaleId, Outcome = outcome,
                TransactionId = transactionId, ProviderTransactionNo = providerNo, Amount = amount, Reason = reason,
                StatusBefore = before, StatusAfter = after.PaymentStatus, ActorUserId = currentUser.UserId, CreatedAt = Now
            };
            db.Add(row);
            await unitOfWork.SaveChangesAsync();
            await unitOfWork.CommitTransactionAsync();

            logger.LogWarning("Admin {UserId} đóng tay khoản {PaymentId} là {Outcome}: {Reason}", currentUser.UserId, paymentId, outcome, reason);
            return (await HistoryAsync(paymentId, ct)).Single(x => x.Id == row.Id);
        }
        catch (DbUpdateConcurrencyException)
        {
            await unitOfWork.RollbackTransactionAsync();
            unitOfWork.ClearChangeTracker();
            throw new ConflictException("Khoản thanh toán vừa thay đổi (cổng vừa báo kết quả?); tải lại hàng đợi.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            unitOfWork.ClearChangeTracker();
            throw;
        }
    }
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/payments/reconciliation/payments/{paymentId:int}")]
public class PaymentManualResolutionController(IPaymentManualResolutionService service) : ControllerBase
{
    [HttpPost("close-not-paid")]
    [ProducesResponseType<PaymentManualResolutionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CloseNotPaid(int paymentId, ClosePaymentNotPaidDto dto, CancellationToken ct) =>
        Ok(await service.CloseNotPaidAsync(paymentId, dto, ct));

    [HttpPost("close-paid")]
    [ProducesResponseType<PaymentManualResolutionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClosePaid(int paymentId, ClosePaymentPaidDto dto, CancellationToken ct) =>
        Ok(await service.ClosePaidAsync(paymentId, dto, ct));

    [HttpGet("manual-resolutions")]
    [ProducesResponseType<List<PaymentManualResolutionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> History(int paymentId, CancellationToken ct) => Ok(await service.HistoryAsync(paymentId, ct));
}
