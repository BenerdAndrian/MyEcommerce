using System.Globalization;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// Một khoản hoàn của trả hàng; Offset = bù trừ vào đơn đổi tại quầy (không chi tiền)
public sealed record ReturnRefundPart(PaymentRefund Refund, bool Offset);

public class PaymentRefundDto
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public int OrderId { get; set; }
    public int? PaymentTransactionId { get; set; }
    public int? AfterSaleId { get; set; }
    public int? OrderItemId { get; set; }
    public int? RefundedQuantity { get; set; }
    public decimal Amount { get; set; }
    public decimal ProductAmount { get; set; }
    public decimal ShippingAmount { get; set; }
    public decimal OtherAmount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public PaymentRefundReason Reason { get; set; }
    public PaymentRefundStatus Status { get; set; }
    public string? ProviderReference { get; set; }
    public string? Note { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ProviderAcceptedAt { get; set; }
    public DateTime? FailedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int? CompletedByUserId { get; set; }
    public string? ProviderCode { get; set; }
    public string? ProviderRequestId { get; set; }
    public int? SourceTransactionId { get; set; }
    public int ProviderCheckAttempts { get; set; }
    public DateTime? NextProviderCheckAt { get; set; }
    public string? RecipientBankName { get; set; }
    public string? RecipientAccountNumber { get; set; }
    public string? RecipientAccountName { get; set; }
    public DateTime? PayoutBlockedAt { get; set; }
    public string? PayoutBlockedReason { get; set; }
    public string? LastProviderResult { get; set; }
    public DateTime? ReviewRequiredAt { get; set; }
}

public class PaymentRefundEventDto
{
    public int Id { get; set; }
    public PaymentRefundStatus? FromStatus { get; set; }
    public PaymentRefundStatus ToStatus { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string? ProviderReference { get; set; }
    public string? Note { get; set; }
    public DateTime OccurredAt { get; set; }
    public DateTime RecordedAt { get; set; }
    public int? ActorUserId { get; set; }
}

public class CompletePaymentRefundDto
{
    // Mã giao dịch hoàn tiền ở cổng merchant/provider (bắt buộc để đối chiếu). Độ dài = cột DB (quá dài → 400, không 500)
    [System.ComponentModel.DataAnnotations.StringLength(100)]
    public string ProviderReference { get; set; } = string.Empty;
    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Note { get; set; }
}

public class PaymentRefundNoteDto
{
    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Note { get; set; }
}

public class FailPaymentRefundDto
{
    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string Reason { get; set; } = string.Empty;
    [System.ComponentModel.DataAnnotations.StringLength(100)]
    public string? ProviderReference { get; set; }
}

public interface IPaymentRefundService
{
    // Thêm nghĩa vụ hoàn tiền vào unit of work hiện tại (caller SaveChanges). false = đã có (idempotent).
    // Không truyền productAmount/shippingAmount: toàn bộ ghi vào OtherAmount.
    Task<bool> AddObligationAsync(
        Payment payment,
        PaymentTransaction? transaction,
        decimal amount,
        string currency,
        PaymentRefundReason reason,
        string idempotencyKey,
        decimal? productAmount = null,
        decimal? shippingAmount = null);

    // s15v CC1d: đơn online ĐÃ TRẢ bị hủy (duyệt yêu cầu hủy, hết hạn / cửa hàng hủy phiếu nhận hàng) → hoàn đủ payment,
    // tách tiền hàng (+ add-on) / phí ship theo snapshot dòng hàng. Một khóa / payment → hai luồng hủy không ghi hoàn hai lần.
    // Caller SaveChanges. false = chưa thanh toán hoặc đã ghi trước đó. order cần OrderItems.
    Task<bool> AddOrderCancelledAsync(Payment payment, Order order);

    // Trả hàng đạt kiểm định: hoàn tiền hàng thực trả + phí ship thực trả đã phân bổ của số lượng trả
    // (policy 6). Chạy trong transaction của caller (caller SaveChanges). Rỗng = không có gì để hoàn
    // (chưa thanh toán, quà tặng, giá 0) hoặc đã ghi trước đó. ✏️ s15v: đơn nhiều phần thanh toán (tại quầy) → một
    // khoản / phần, tiền mặt trước (RefundAllocationRules); đơn một payment như cũ.
    // offset (s15v đổi hàng tại quầy): phần tiền tối đa được bù thẳng vào đơn mới (đánh dấu Offset; caller hoàn tất không chi tiền).
    // includeShipping = false: trả hàng vì lý do phía khách không hoàn phí ship lượt giao; deduction: trừ vào tiền hàng (phí gửi trả khách chịu), ghi deductionNote
    Task<List<ReturnRefundPart>> AddAfterSaleReturnAsync(int afterSaleId, OrderItem orderItem, int quantity, decimal offset = 0m,
        bool includeShipping = true, decimal deduction = 0m, string? deductionNote = null);

    // s15v hủy một dòng tại quầy: hoàn `amount` (đã tính bằng PosLineCancelRules, không vượt phần đã phân bổ) cho `quantity` đơn vị của dòng,
    // chia theo phần thanh toán (tiền mặt trước), không vượt số còn hoàn được của từng payment. Idempotent theo key. Caller SaveChanges.
    // otherAmount: phần không phải tiền hàng trong amount (phí phục vụ, DineIn 2b) → OtherAmount của khoản hoàn (hóa đơn điều chỉnh "khác")
    Task<List<ReturnRefundPart>> AddPosLineCancelAsync(OrderItem orderItem, int quantity, decimal amount, string key, decimal otherAmount = 0m);

    // Đổi hàng rẻ hơn giá đã trả (policy 22): hoàn phần chênh lệch (tiền hàng). Idempotent theo after-sale.
    // Chạy trong transaction của caller. null = đã ghi trước đó hoặc đơn chưa thu tiền.
    Task<PaymentRefund?> AddAfterSaleExchangeGapAsync(int afterSaleId, int orderId, decimal amount);

    // AS1 (2026-11-01): hoàn phần còn hoàn được của một khoản thanh toán after-sale (khách trả trước nhưng không dùng tới).
    // Toàn bộ vào ShippingAmount. Idempotent theo payment. Caller SaveChanges. false = chưa thu tiền / đã ghi / không còn gì để hoàn.
    Task<bool> AddAfterSalePrepaymentUnusedAsync(Payment payment);

    // Khoản thu gộp đổi hàng: hoàn tối đa `amount` (phí ship thu dư) từ một payment after-sale, không vượt phần còn hoàn được.
    // Idempotent theo payment (một lần quyết toán). Caller SaveChanges. Trả về số đã ghi (0 = không ghi)
    Task<decimal> AddAfterSaleChargeOverpaidAsync(Payment payment, decimal amount, string note);

    // s15t: Admin hoàn phí một add-on cho after-sale (số tiền đã kiểm theo AddOnRefundRules). Idempotent theo
    // (after-sale, add-on); không vượt tiền còn hoàn được của payment. Chạy trong transaction của caller.
    Task<PaymentRefund?> AddAfterSaleAddOnAsync(int afterSaleId, OrderItem orderItem, OrderItemAddOn addOn, decimal amount, string reason);

    // s15t: tổng đã ghi hoàn (trừ đã hủy) cho từng add-on của dòng hàng
    Task<Dictionary<int, decimal>> GetAddOnRefundedAsync(int orderItemId);

    // s15t: add-on đã có nghĩa vụ hoàn cho after-sale này (mọi trạng thái, khớp khóa idempotency → không ghi lần 2)
    Task<HashSet<int>> GetAddOnIdsRecordedForAfterSaleAsync(int afterSaleId);

    // Lọc tùy chọn theo đơn / yêu cầu đổi trả (Admin tra khoản hoàn của một đơn; luồng add-on đọc lại khoản vừa tạo)
    Task<List<PaymentRefundDto>> GetAsync(PaymentRefundStatus? status, int take, int? orderId = null, int? afterSaleId = null);
    // Khách: khoản hoàn của đơn mình (đơn người khác / không có → danh sách rỗng), bỏ khoản đã hủy
    Task<List<CustomerRefundDto>> GetForMyOrderAsync(int orderId);
    Task<PaymentRefundDto> GetByIdAsync(int refundId, CancellationToken cancellationToken = default);

    // s15v HT3: ghi tài khoản nhận hoàn của khách (đã chuẩn hóa) + một dòng lịch sử. Chỉ khi Pending / Approved / Failed (409).
    // Caller SaveChanges (chạy trong transaction của luồng gọi).
    Task SetRecipientAsync(int refundId, RefundRecipient recipient, CancellationToken cancellationToken = default);
    // Khách / Admin nhập tài khoản nhận cho khoản phải chuyển khoản (COD…) — tự lưu
    Task<CustomerRefundDto> SetMyRecipientAsync(int orderId, int refundId, RefundRecipient recipient, CancellationToken cancellationToken = default);
    Task<PaymentRefundDto> SetRecipientByAdminAsync(int refundId, RefundRecipient recipient, CancellationToken cancellationToken = default);
    Task<List<PaymentRefundEventDto>> GetEventsAsync(int refundId);

    // Admin duyệt: CHƯA phải hoàn thành công
    Task<PaymentRefundDto> ApproveAsync(int refundId, string? note, CancellationToken cancellationToken = default);
    // Xác nhận tiền đã hoàn (mã tham chiếu bắt buộc) → Completed
    Task<PaymentRefundDto> CompleteAsync(int refundId, CompletePaymentRefundDto dto, CancellationToken cancellationToken = default);
    Task<PaymentRefundDto> FailAsync(int refundId, FailPaymentRefundDto dto, CancellationToken cancellationToken = default);
    Task<PaymentRefundDto> CancelAsync(int refundId, string? note, CancellationToken cancellationToken = default);

    // Gửi ĐÚNG 1 lệnh hoàn qua API provider cho nghĩa vụ đã duyệt: giành quyền gửi (Approved →
    // SubmittedToProvider + mã yêu cầu, lưu DB) rồi mới gọi cổng. Kết quả chưa rõ → giữ Submitted, đối soát sau.
    Task<PaymentRefundDto> SubmitToProviderAsync(int refundId, CancellationToken cancellationToken = default);

    // s15v TD1: chuyển khoản hoàn tới tài khoản nhận (HT3) qua nhà cung cấp chi hộ — cùng khuôn với SubmitToProviderAsync: chỉ Approved,
    // giành quyền (Approved → SubmittedToProvider + mã lệnh, LƯU trước khi gọi), kết quả chưa rõ → đối soát (ReconcileWithProviderAsync), không gửi lại.
    Task<PaymentRefundDto> SubmitPayoutAsync(int refundId, IPayoutProvider provider, CancellationToken cancellationToken = default);

    // Hỏi cổng kết quả lệnh hoàn đã gửi (chỉ đọc, không gửi lại). Chưa rõ → backoff, đủ ngưỡng → cần admin xem.
    Task<PaymentRefundDto> ReconcileWithProviderAsync(int refundId, CancellationToken cancellationToken = default);

    // Lệnh hoàn đã gửi chưa có kết quả cuối, đến hạn đối soát
    Task<List<int>> GetDueForProviderCheckAsync(DateTime now, int take = 50);
}

public class PaymentRefundService : IPaymentRefundService
{
    private const int MaxTake = 200;

    private readonly IBaseRepository<PaymentRefund> _refundRepository;
    private readonly IBaseRepository<PaymentRefundEvent> _eventRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly IPaymentProviderRegistry _providers;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly UnpaidOrderOptions _reconcileOptions;
    private readonly ILogger<PaymentRefundService> _logger;
    private readonly IDomainEventOutbox _domainEvents;
    private readonly PayoutProviderSelector? _payouts;

    // COD: tiền hãng đã thu của khách (gốc hoàn khi hãng chưa chuyển về); null trong test dựng tay = không có COD
    private readonly ICodCollections? _codCollections;

    // Gốc hoàn của một khoản thanh toán đơn (RefundablePaymentRules); null = chưa thu tiền của khách
    private async Task<decimal?> RefundBaseAsync(Payment payment)
    {
        var collected = payment.PaymentStatus == PaymentStatus.Pending && _codCollections != null
            ? await _codCollections.CollectedByCarrierAsync(payment.OrderId)
            : 0m;
        return RefundablePaymentRules.Base(payment.PaymentStatus, payment.Amount, collected);
    }

    public PaymentRefundService(
        IBaseRepository<PaymentRefund> refundRepository,
        IBaseRepository<PaymentRefundEvent> eventRepository,
        IPaymentRepository paymentRepository,
        IPaymentTransactionRepository paymentTransactionRepository,
        IOrderRepository orderRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IPaymentProviderRegistry providers,
        IPaymentMethodRepository paymentMethodRepository,
        IOptions<UnpaidOrderOptions> reconcileOptions,
        ILogger<PaymentRefundService> logger,
        IDomainEventOutbox domainEvents,
        PayoutProviderSelector? payouts = null,
        ICodCollections? codCollections = null)
    {
        _codCollections = codCollections;
        _domainEvents = domainEvents;
        _payouts = payouts;
        _refundRepository = refundRepository;
        _eventRepository = eventRepository;
        _paymentRepository = paymentRepository;
        _paymentTransactionRepository = paymentTransactionRepository;
        _orderRepository = orderRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _providers = providers;
        _paymentMethodRepository = paymentMethodRepository;
        _reconcileOptions = reconcileOptions.Value;
        _logger = logger;
    }

    public async Task<bool> AddObligationAsync(
        Payment payment,
        PaymentTransaction? transaction,
        decimal amount,
        string currency,
        PaymentRefundReason reason,
        string idempotencyKey,
        decimal? productAmount = null,
        decimal? shippingAmount = null)
    {
        if (amount <= 0)
            return false;

        var existing = await _refundRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == idempotencyKey));
        if (existing.Count > 0)
            return false;

        var product = Math.Max(0m, productAmount ?? 0m);
        var shipping = Math.Max(0m, shippingAmount ?? 0m);

        // Phân rã không khớp tổng (đơn cũ không có snapshot): phần chênh vào OtherAmount
        if (product + shipping > amount)
        {
            product = 0m;
            shipping = 0m;
        }

        await AddRefundAsync(new PaymentRefund
        {
            Payment = payment,
            OrderId = payment.OrderId,
            PaymentTransaction = transaction,
            Amount = amount,
            ProductAmount = product,
            ShippingAmount = shipping,
            OtherAmount = amount - product - shipping,
            Currency = currency,
            Reason = reason,
            IdempotencyKey = idempotencyKey
        });

        return true;
    }

    public Task<bool> AddOrderCancelledAsync(Payment payment, Order order) =>
        payment.PaymentStatus != PaymentStatus.Paid
            ? Task.FromResult(false)
            : AddObligationAsync(
                payment,
                transaction: null,
                payment.Amount,
                order.Currency,
                PaymentRefundReason.OrderCancelled,
                $"cancel:payment:{payment.Id}",
                productAmount: order.OrderItems.Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x)),
                shippingAmount: order.OrderItems.Sum(OrderItemPricing.PaidShippingAmount));

    public async Task<bool> AddAfterSalePrepaymentUnusedAsync(Payment payment)
    {
        if (payment.AfterSaleId == null || payment.PaymentStatus is not (PaymentStatus.Paid or PaymentStatus.PartiallyRefunded))
            return false;
        var committed = (await _refundRepository.GetAllAsync(q => q.Where(x => x.PaymentId == payment.Id && x.Status != PaymentRefundStatus.Cancelled)))
            .Sum(x => x.Amount);
        var refundable = Math.Max(0m, payment.Amount - committed);
        var key = $"aftersale-payment:{payment.Id}:unused";
        if (refundable <= 0m || (await _refundRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == key))).Count > 0)
            return false;
        var order = await _orderRepository.GetByIdAsync(payment.OrderId) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        await AddRefundAsync(new PaymentRefund
        {
            Payment = payment, OrderId = order.Id, AfterSaleId = payment.AfterSaleId, Amount = refundable, ProductAmount = 0m,
            ShippingAmount = refundable, OtherAmount = 0m, Currency = order.Currency, Reason = PaymentRefundReason.AfterSalePrepaymentUnused,
            IdempotencyKey = key
        });
        return true;
    }

    public async Task<decimal> AddAfterSaleChargeOverpaidAsync(Payment payment, decimal amount, string note)
    {
        if (amount <= 0m || payment.AfterSaleId == null || payment.PaymentStatus is not (PaymentStatus.Paid or PaymentStatus.PartiallyRefunded))
            return 0m;
        var key = $"aftersale-payment:{payment.Id}:charge-overpaid";
        if ((await _refundRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == key))).Count > 0)
            return 0m;
        var committed = (await _refundRepository.GetAllAsync(q => q.Where(x => x.PaymentId == payment.Id && x.Status != PaymentRefundStatus.Cancelled)))
            .Sum(x => x.Amount);
        var refund = Math.Min(amount, Math.Max(0m, payment.Amount - committed));
        if (refund <= 0m)
            return 0m;
        var tracked = (await _paymentRepository.GetAllAsync(q => q.AsTracking().Where(x => x.Id == payment.Id))).Single();
        var order = await _orderRepository.GetByIdAsync(payment.OrderId) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        await AddRefundAsync(new PaymentRefund
        {
            Payment = tracked, OrderId = order.Id, AfterSaleId = payment.AfterSaleId, Amount = refund, ProductAmount = 0m,
            ShippingAmount = refund, OtherAmount = 0m, Currency = order.Currency, Reason = PaymentRefundReason.AfterSaleChargeOverpaid,
            IdempotencyKey = key, Note = note
        });
        return refund;
    }

    public async Task<PaymentRefund?> AddAfterSaleExchangeGapAsync(int afterSaleId, int orderId, decimal amount)
    {
        var idempotencyKey = $"aftersale:{afterSaleId}:exchange-gap";

        if ((await _refundRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == idempotencyKey))).Count > 0)
            return null;

        if (amount <= 0m)
            return null;

        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);

        if (payment == null || await RefundBaseAsync(payment) is not { } refundBase)
            return null;

        var order = await _orderRepository.GetByIdAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        var alreadyCommitted = (await _refundRepository.GetAllAsync(q => q.Where(x =>
                x.PaymentId == payment.Id &&
                x.PaymentTransactionId == null &&
                x.Status != PaymentRefundStatus.Cancelled)))
            .Sum(x => x.Amount);

        var refundable = Math.Min(amount, Math.Max(0m, refundBase - alreadyCommitted));

        if (refundable <= 0m)
            return null;

        var refund = new PaymentRefund
        {
            Payment = payment,
            OrderId = order.Id,
            AfterSaleId = afterSaleId,
            Amount = refundable,
            ProductAmount = refundable,
            ShippingAmount = 0m,
            OtherAmount = 0m,
            Currency = order.Currency,
            Reason = PaymentRefundReason.AfterSaleExchangeGap,
            IdempotencyKey = idempotencyKey,
            Note = refundable < amount ? $"Giới hạn theo số tiền còn có thể hoàn của payment ({refundable})." : null
        };

        await AddRefundAsync(refund);
        return refund;
    }

    public async Task<PaymentRefund?> AddAfterSaleAddOnAsync(int afterSaleId, OrderItem orderItem, OrderItemAddOn addOn, decimal amount, string reason)
    {
        var idempotencyKey = $"aftersale:{afterSaleId}:addon:{addOn.Id}";
        if ((await _refundRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == idempotencyKey))).Count > 0)
            throw new ConflictException($"Add-on \"{addOn.Name}\" đã được ghi hoàn cho yêu cầu này.");

        if (amount <= 0m)
            return null;

        var payment = await _paymentRepository.GetPaymentByOrderId(orderItem.OrderID);
        if (payment == null || await RefundBaseAsync(payment) is not { } refundBase)
            throw new BadRequestException("Đơn hàng chưa được thanh toán nên không có tiền add-on để hoàn.");

        var order = await _orderRepository.GetByIdAsync(orderItem.OrderID)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        var alreadyCommitted = (await _refundRepository.GetAllAsync(q => q.Where(x =>
                x.PaymentId == payment.Id &&
                x.PaymentTransactionId == null &&
                x.Status != PaymentRefundStatus.Cancelled)))
            .Sum(x => x.Amount);
        var available = Math.Max(0m, refundBase - alreadyCommitted);
        var refundable = Math.Min(amount, available);
        if (refundable <= 0m)
            return null;

        var refund = new PaymentRefund
        {
            Payment = payment,
            OrderId = order.Id,
            AfterSaleId = afterSaleId,
            OrderItemId = orderItem.Id,
            OrderItemAddOnId = addOn.Id,
            Amount = refundable,
            ProductAmount = refundable,
            ShippingAmount = 0m,
            OtherAmount = 0m,
            Currency = order.Currency,
            Reason = PaymentRefundReason.AfterSaleAddOn,
            IdempotencyKey = idempotencyKey,
            Note = refundable < amount
                ? $"{reason} (giới hạn theo số tiền còn có thể hoàn của payment: {available})"
                : reason
        };

        await AddRefundAsync(refund);
        return refund;
    }

    public async Task<Dictionary<int, decimal>> GetAddOnRefundedAsync(int orderItemId) =>
        (await _refundRepository.GetAllAsync(q => q.Where(x =>
            x.OrderItemId == orderItemId &&
            x.OrderItemAddOnId != null &&
            x.Status != PaymentRefundStatus.Cancelled)))
        .GroupBy(x => x.OrderItemAddOnId!.Value)
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

    public async Task<HashSet<int>> GetAddOnIdsRecordedForAfterSaleAsync(int afterSaleId) =>
        (await _refundRepository.GetAllAsync(q => q.Where(x => x.AfterSaleId == afterSaleId && x.OrderItemAddOnId != null)))
        .Select(x => x.OrderItemAddOnId!.Value)
        .ToHashSet();

    public async Task<List<ReturnRefundPart>> AddAfterSaleReturnAsync(int afterSaleId, OrderItem orderItem, int quantity, decimal offset = 0m,
        bool includeShipping = true, decimal deduction = 0m, string? deductionNote = null)
    {
        var idempotencyKey = $"aftersale:{afterSaleId}:return";

        var existing = await _refundRepository.GetAllAsync(q => q.Where(x =>
            x.IdempotencyKey == idempotencyKey || x.IdempotencyKey.StartsWith(idempotencyKey + ":")));
        if (existing.Count > 0)
            return [];

        if (orderItem.IsFreeLine || quantity <= 0)
            return [];

        // Chưa thu tiền của khách (online chưa trả, COD chưa giao) thì không có gì để hoàn bằng tiền; COD đã giao mà hãng chưa
        // chuyển về vẫn hoàn được, tối đa phần hãng đã thu (RefundablePaymentRules)
        // Tracking: khoản hoàn gắn vào entity payment (không gắn bản detached → EF thêm lại phương thức thanh toán)
        var candidates = await _paymentRepository.GetAllAsync(q => q
            .AsTracking()
            .Include(x => x.PaymentMethods)
            .Where(x => x.OrderId == orderItem.OrderID && x.AfterSaleId == null &&
                (x.PaymentStatus == PaymentStatus.Paid || x.PaymentStatus == PaymentStatus.PartiallyRefunded ||
                 x.PaymentStatus == PaymentStatus.Pending)));
        var bases = new Dictionary<int, decimal>();
        foreach (var candidate in candidates)
            if (await RefundBaseAsync(candidate) is { } refundBase)
                bases[candidate.Id] = refundBase;
        var payments = candidates.Where(x => bases.ContainsKey(x.Id)).ToList();
        if (payments.Count == 0)
            return [];

        var order = await _orderRepository.GetByIdAsync(orderItem.OrderID)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        // Các lần hoàn trước của cùng dòng hàng (không tính nghĩa vụ đã hủy): hoàn lũy kế theo đơn vị
        var previous = await _refundRepository.GetAllAsync(q => q.Where(x =>
            x.OrderItemId == orderItem.Id &&
            x.Reason == PaymentRefundReason.AfterSaleReturn &&
            x.Status != PaymentRefundStatus.Cancelled));

        // s15v: đơn vị đã hủy tại quầy (PosLineCancelled) là các đơn vị đầu tiên của dòng → trả hàng sau đó chia phần còn lại
        var refundedUnits = previous.Sum(x => x.RefundedQuantity ?? 0) + orderItem.CancelledQuantity;

        // s15t (user 2026-10-23): add-on KHÔNG tự hoàn theo hàng trả — Admin quyết định từng add-on (api/after-sales/{id}/addon-refunds)
        var product = OrderItemPricing.ShareForUnits(
            OrderItemPricing.PaidProductAmount(orderItem), orderItem.Quantity, refundedUnits, quantity, order.Currency);

        var shipping = includeShipping
            ? OrderItemPricing.ShareForUnits(
                OrderItemPricing.PaidShippingAmount(orderItem), orderItem.Quantity, refundedUnits, quantity, order.Currency)
            : 0m;

        // Phí gửi trả khách chịu: dương = trừ vào tiền hàng (không bao giờ âm); âm = hoàn lại phí ship khách đã trả dư
        // (vào phần phí ship của khoản hoàn). Money trail: ghi chú trên khoản hoàn
        if (deduction > 0m)
            product -= Math.Min(product, deduction);
        else
            shipping += -deduction;

        // Không hoàn vượt số tiền đã thu của từng payment
        var paymentIds = payments.Select(x => x.Id).ToList();
        var committed = (await _refundRepository.GetAllAsync(q => q.Where(x =>
                paymentIds.Contains(x.PaymentId) &&
                x.PaymentTransactionId == null &&
                x.Status != PaymentRefundStatus.Cancelled)))
            .GroupBy(x => x.PaymentId)
            .ToDictionary(x => x.Key, x => x.Sum(r => r.Amount));
        var parts = payments.Select(x => new RefundAllocationRules.Part(
            x.Id, x.PaymentMethods != null && PaymentMethodRules.RefundsAsCashAtCounter(x.PaymentMethods.PaymentMethodType),
            Math.Max(0m, bases[x.Id] - committed.GetValueOrDefault(x.Id)))).ToList();

        var wanted = product + shipping;
        var allocation = RefundAllocationRules.Allocate(wanted, parts, offset);
        var allocated = allocation.Sum(x => x.Amount);
        string? note = allocated < wanted
            ? $"Giới hạn theo số tiền còn có thể hoàn của payment ({parts.Sum(x => x.Available)})."
            : null;
        note = string.Join(" ", new[] { deductionNote, note }.Where(x => !string.IsNullOrEmpty(x)));
        if (note.Length == 0)
            note = null;

        var created = new List<ReturnRefundPart>();
        var productLeft = Math.Min(product, allocated);
        foreach (var (paymentId, amount, isOffset) in allocation)
        {
            // Tiền hàng trước, phần còn lại là phí ship (đơn tại quầy không có ship)
            var productPart = Math.Min(productLeft, amount);
            productLeft -= productPart;
            var refund = new PaymentRefund
            {
                Payment = payments.Single(x => x.Id == paymentId),
                OrderId = order.Id,
                AfterSaleId = afterSaleId,
                OrderItemId = orderItem.Id,
                // Số đơn vị ghi ở phần đầu (đếm lũy kế đơn vị đã hoàn theo dòng hàng), các phần sau 0
                RefundedQuantity = created.Count == 0 ? quantity : 0,
                Amount = amount,
                ProductAmount = productPart,
                ShippingAmount = amount - productPart,
                OtherAmount = 0m,
                Currency = order.Currency,
                Reason = PaymentRefundReason.AfterSaleReturn,
                IdempotencyKey = created.Count == 0 ? idempotencyKey : $"{idempotencyKey}:{(isOffset ? "x" : "p")}{paymentId}",
                Note = isOffset ? RefundAllocationRules.OffsetNote : note
            };
            await AddRefundAsync(refund);
            created.Add(new ReturnRefundPart(refund, isOffset));
        }
        return created;
    }

    public async Task<List<ReturnRefundPart>> AddPosLineCancelAsync(OrderItem orderItem, int quantity, decimal amount, string key, decimal otherAmount = 0m)
    {
        var idempotencyKey = $"pos:line-cancel:{key}";
        if ((await _refundRepository.GetAllAsync(q => q.Where(x =>
                x.IdempotencyKey == idempotencyKey || x.IdempotencyKey.StartsWith(idempotencyKey + ":")))).Count > 0)
            return [];
        if (orderItem.IsFreeLine || quantity <= 0 || amount <= 0m)
            return [];

        var payments = await _paymentRepository.GetAllAsync(q => q
            .AsTracking()
            .Include(x => x.PaymentMethods)
            .Where(x => x.OrderId == orderItem.OrderID && x.AfterSaleId == null &&
                (x.PaymentStatus == PaymentStatus.Paid || x.PaymentStatus == PaymentStatus.PartiallyRefunded)));
        if (payments.Count == 0)
            return [];
        var order = await _orderRepository.GetByIdAsync(orderItem.OrderID) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        var paymentIds = payments.Select(x => x.Id).ToList();
        var committed = (await _refundRepository.GetAllAsync(q => q.Where(x =>
                paymentIds.Contains(x.PaymentId) && x.PaymentTransactionId == null && x.Status != PaymentRefundStatus.Cancelled)))
            .GroupBy(x => x.PaymentId)
            .ToDictionary(x => x.Key, x => x.Sum(r => r.Amount));
        var parts = payments.Select(x => new RefundAllocationRules.Part(
            x.Id, x.PaymentMethods != null && PaymentMethodRules.RefundsAsCashAtCounter(x.PaymentMethods.PaymentMethodType),
            Math.Max(0m, x.Amount - committed.GetValueOrDefault(x.Id)))).ToList();

        var created = new List<ReturnRefundPart>();
        // Tiền hàng trước, phần còn lại là phí (phí phục vụ)
        var productLeft = Math.Max(0m, amount - otherAmount);
        foreach (var (paymentId, share) in RefundAllocationRules.Allocate(amount, parts))
        {
            var productPart = Math.Min(productLeft, share);
            productLeft -= productPart;
            var refund = new PaymentRefund
            {
                Payment = payments.Single(x => x.Id == paymentId),
                OrderId = order.Id,
                OrderItemId = orderItem.Id,
                // Số đơn vị ghi ở phần đầu (đếm lũy kế đơn vị đã hoàn theo dòng), các phần sau 0
                RefundedQuantity = created.Count == 0 ? quantity : 0,
                Amount = share,
                ProductAmount = productPart,
                ShippingAmount = 0m,
                OtherAmount = share - productPart,
                Currency = order.Currency,
                Reason = PaymentRefundReason.PosLineCancelled,
                IdempotencyKey = created.Count == 0 ? idempotencyKey : $"{idempotencyKey}:p{paymentId}"
            };
            await AddRefundAsync(refund);
            created.Add(new ReturnRefundPart(refund, false));
        }
        return created;
    }

    public async Task<List<CustomerRefundDto>> GetForMyOrderAsync(int orderId)
    {
        var userId = _currentUserService.UserId;
        // ⚙️ Phạm vi chủ đơn nằm trong truy vấn (không đọc đơn rồi so sánh)
        var refunds = await _refundRepository.GetAllAsync(q => q
            .Include(x => x.Payment).ThenInclude(x => x.PaymentMethods)
            .Where(x => x.OrderId == orderId && x.Payment.Orders.UserID == userId && x.Status != PaymentRefundStatus.Cancelled)
            .OrderBy(x => x.CreatedAt));

        return refunds.Select(x => new CustomerRefundDto
        {
            RefundId = x.Id,
            AfterSaleId = x.AfterSaleId,
            Amount = x.Amount,
            Currency = x.Currency,
            Reason = x.Reason,
            Status = x.Status,
            CreatedAt = x.CreatedAt,
            CompletedAt = x.CompletedAt,
            NeedsBankAccount = NeedsBankAccount(x),
            RecipientMasked = RefundRecipientRules.Masked(x.RecipientBankName, x.RecipientAccountNumber)
        }).ToList();
    }

    private bool NeedsBankAccount(PaymentRefund refund) =>
        RefundRecipientRules.NeedsBankAccount(
            _providers.Find(refund.Payment.PaymentMethods?.PaymentCode) != null,
            refund.Payment.PaymentMethods != null && PaymentMethodRules.RefundsAsCashAtCounter(refund.Payment.PaymentMethods.PaymentMethodType),
            refund.Status,
            refund.RecipientAccountNumber != null);

    // Khách nhập tài khoản nhận cho khoản hoàn của đơn mình (chỉ khoản phải chuyển khoản: COD…; khoản hoàn về cổng thì không đổi hướng được)
    public async Task<CustomerRefundDto> SetMyRecipientAsync(int orderId, int refundId, RefundRecipient recipient, CancellationToken cancellationToken = default)
    {
        var userId = _currentUserService.UserId;
        var refund = (await _refundRepository.GetAllAsync(q => q
                .Include(x => x.Payment).ThenInclude(x => x.PaymentMethods)
                .Where(x => x.Id == refundId && x.OrderId == orderId && x.Payment.Orders.UserID == userId && x.Status != PaymentRefundStatus.Cancelled)))
            .SingleOrDefault() ?? throw new NotFoundException("Không tìm thấy khoản hoàn tiền.");
        if (_providers.Find(refund.Payment.PaymentMethods?.PaymentCode) != null)
            throw new BadRequestException("Khoản này hoàn về đúng phương thức bạn đã thanh toán, không cần tài khoản nhận.");
        await SetRecipientAsync(refundId, recipient, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return (await GetForMyOrderAsync(orderId)).Single(x => x.RefundId == refundId);
    }

    // Admin nhập tài khoản nhận (khách báo qua điện thoại / chat)
    public async Task<PaymentRefundDto> SetRecipientByAdminAsync(int refundId, RefundRecipient recipient, CancellationToken cancellationToken = default)
    {
        await SetRecipientAsync(refundId, recipient, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetByIdAsync(refundId, cancellationToken);
    }

    public async Task<List<PaymentRefundDto>> GetAsync(PaymentRefundStatus? status, int take, int? orderId = null, int? afterSaleId = null)
    {
        var refunds = await _refundRepository.GetAllAsync(q => q
            .Where(x => status == null || x.Status == status)
            .Where(x => orderId == null || x.OrderId == orderId)
            .Where(x => afterSaleId == null || x.AfterSaleId == afterSaleId)
            .OrderBy(x => x.Status)
            .ThenBy(x => x.CreatedAt)
            .Take(Math.Clamp(take, 1, MaxTake)));

        return refunds.Select(ToDto).ToList();
    }

    public async Task<List<PaymentRefundEventDto>> GetEventsAsync(int refundId)
    {
        _ = await _refundRepository.GetByIdAsync(refundId)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu hoàn tiền.");

        var events = await _eventRepository.GetAllAsync(q => q
            .Where(x => x.PaymentRefundId == refundId)
            .OrderBy(x => x.RecordedAt)
            .ThenBy(x => x.Id));

        return events.Select(x => new PaymentRefundEventDto
        {
            Id = x.Id,
            FromStatus = x.FromStatus,
            ToStatus = x.ToStatus,
            Amount = x.Amount,
            Currency = x.Currency,
            ProviderReference = x.ProviderReference,
            Note = x.Note,
            OccurredAt = x.OccurredAt,
            RecordedAt = x.RecordedAt,
            ActorUserId = x.ActorUserId
        }).ToList();
    }

    public async Task<PaymentRefundDto> GetByIdAsync(int refundId, CancellationToken cancellationToken = default) =>
        ToDto(await GetForUpdateAsync(refundId));

    public async Task SetRecipientAsync(int refundId, RefundRecipient recipient, CancellationToken cancellationToken = default)
    {
        var refund = await GetForUpdateAsync(refundId);
        if (!RefundRecipientRules.CanChange(refund.Status))
            throw new ConflictException("Khoản hoàn đã gửi đi hoặc đã xong: không đổi được tài khoản nhận.");
        if ((refund.RecipientBankName, refund.RecipientAccountNumber, refund.RecipientAccountName) ==
            (recipient.BankName, recipient.AccountNumber, recipient.AccountName))
            return;
        var now = Now();
        (refund.RecipientBankName, refund.RecipientAccountNumber, refund.RecipientAccountName) =
            (recipient.BankName, recipient.AccountNumber, recipient.AccountName);
        // Lịch sử: trạng thái giữ nguyên, ghi ai đổi tài khoản nhận lúc nào (4 số cuối, không chép đủ số tài khoản vào ghi chú)
        await _eventRepository.AddAsync(new PaymentRefundEvent
        {
            PaymentRefundId = refund.Id,
            FromStatus = refund.Status,
            ToStatus = refund.Status,
            Amount = refund.Amount,
            Currency = refund.Currency,
            IdempotencyKey = $"refund:{refund.Id}:recipient:{now.Ticks}",
            Note = $"Tài khoản nhận hoàn: {recipient.BankName} ****{recipient.AccountNumber[^Math.Min(4, recipient.AccountNumber.Length)..]}",
            OccurredAt = now,
            RecordedAt = now,
            ActorUserId = ActorUserId()
        });
    }

    public async Task<PaymentRefundDto> ApproveAsync(int refundId, string? note, CancellationToken cancellationToken = default)
    {
        var refund = await GetForUpdateAsync(refundId);
        var now = Now();

        await TransitionAsync(refund, PaymentRefundStatus.Approved, $"refund:{refund.Id}:approved:{refund.FailedAt?.Ticks ?? 0}", now, note, null);

        refund.ApprovedAt = now;
        refund.ApprovedByUserId = ActorUserId();
        refund.FailureReason = null;
        // Duyệt lại sau Failed = lệnh mới: bỏ mã lệnh cũ (worker chỉ nhặt dòng ProviderRequestId null) và SubmittedAt (không tính vào hạn mức ngày)
        (refund.ProviderRequestId, refund.ProviderCode, refund.SubmittedAt) = (null, null, null);

        await SaveAsync(cancellationToken);
        return ToDto(refund);
    }

    // Admin đã hoàn ở cổng merchant (hoặc provider xác nhận): chốt Completed + trạng thái payment
    public async Task<PaymentRefundDto> CompleteAsync(
        int refundId,
        CompletePaymentRefundDto dto,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.ProviderReference))
            throw new BadRequestException("Phải nhập mã giao dịch hoàn tiền.");

        var refund = await GetForUpdateAsync(refundId);

        if (refund.Status == PaymentRefundStatus.Pending)
            throw new BadRequestException("Yêu cầu hoàn tiền phải được duyệt trước khi xác nhận đã hoàn.");

        var now = Now();
        var reference = dto.ProviderReference.Trim();

        await TransitionAsync(refund, PaymentRefundStatus.Completed, $"refund:{refund.Id}:completed", now, dto.Note, reference);

        refund.ProviderReference = reference;
        refund.Note = dto.Note ?? refund.Note;
        refund.CompletedAt = now;
        refund.CompletedByUserId = ActorUserId();

        await ApplyPaymentRefundStatusAsync(refund);

        await SaveAsync(cancellationToken);
        return ToDto(refund);
    }

    public async Task<PaymentRefundDto> FailAsync(int refundId, FailPaymentRefundDto dto, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Reason))
            throw new BadRequestException("Phải nhập lý do thất bại.");

        var refund = await GetForUpdateAsync(refundId);
        var now = Now();

        // Lệnh đã gửi cổng mà chưa có kết quả: đánh Failed tay rồi duyệt lại sẽ gửi lệnh thứ 2 trong khi
        // lệnh đầu có thể đã hoàn tiền → chỉ kết quả của cổng (gửi/đối soát) mới được kết luận thất bại
        if (refund.ProviderRequestId != null &&
            refund.Status is PaymentRefundStatus.SubmittedToProvider or PaymentRefundStatus.ProviderAccepted)
        {
            throw new ConflictException(
                "Lệnh hoàn đã gửi cổng thanh toán chưa có kết quả: chỉ đối soát với cổng, không đánh thất bại thủ công.");
        }

        await TransitionAsync(refund, PaymentRefundStatus.Failed, $"refund:{refund.Id}:failed:{now.Ticks}", now, dto.Reason, dto.ProviderReference);

        refund.FailedAt = now;
        refund.FailureReason = dto.Reason.Trim();

        await SaveAsync(cancellationToken);
        return ToDto(refund);
    }

    public async Task<PaymentRefundDto> CancelAsync(int refundId, string? note, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(note))
            throw new BadRequestException("Phải nhập lý do hủy nghĩa vụ hoàn tiền.");

        var refund = await GetForUpdateAsync(refundId);

        await TransitionAsync(refund, PaymentRefundStatus.Cancelled, $"refund:{refund.Id}:cancelled", Now(), note, null);

        refund.Note = note;

        await SaveAsync(cancellationToken);
        return ToDto(refund);
    }

    // =========================================================
    // PROVIDER REFUND API (B2)
    // =========================================================

    public async Task<PaymentRefundDto> SubmitToProviderAsync(int refundId, CancellationToken cancellationToken = default)
    {
        var refund = await GetForUpdateAsync(refundId);

        if (refund.Status == PaymentRefundStatus.Pending)
            throw new BadRequestException("Yêu cầu hoàn tiền phải được duyệt trước khi gửi cổng thanh toán.");

        if (refund.Status != PaymentRefundStatus.Approved)
        {
            throw new ConflictException(
                $"Chỉ gửi cổng thanh toán khi yêu cầu hoàn tiền ở trạng thái Approved (hiện tại {refund.Status}).");
        }

        var payment = await _paymentRepository.GetByIdAsync(refund.PaymentId)
            ?? throw new NotFoundException("Không tìm thấy payment của yêu cầu hoàn tiền.");

        var method = await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId);
        var provider = _providers.Find(method?.PaymentCode)
            ?? throw new BadRequestException("Phương thức thanh toán này không có API hoàn tiền: hoàn thủ công rồi xác nhận kèm mã tham chiếu.");

        if (!provider.IsConfigured)
            throw new BadRequestException("Cổng thanh toán chưa được cấu hình.");

        var source = await ResolveSourceTransactionAsync(refund, payment)
            ?? throw new BadRequestException("Không xác định được giao dịch thanh toán gốc (đã thu tiền) để hoàn.");

        // Số tiền còn hoàn được của giao dịch gốc: trừ các lệnh đã gửi/đã hoàn khác (không hoàn vượt số đã thu)
        var committed = await CommittedAgainstSourceAsync(refund, source);
        var remaining = source.Amount - committed;

        if (refund.Amount <= 0m || refund.Amount > remaining)
        {
            throw new BadRequestException(
                $"Số tiền hoàn {refund.Amount} vượt số tiền còn hoàn được của giao dịch gốc ({Math.Max(0m, remaining)}).");
        }

        var now = Now();
        var requestId = Guid.NewGuid().ToString("N");

        // Giành quyền gửi: lưu Submitted + mã yêu cầu TRƯỚC khi gọi cổng. Status là concurrency token:
        // 2 admin/2 tab bấm cùng lúc thì chỉ 1 bên lưu được, bên kia 409 và không gọi cổng.
        await TransitionAsync(
            refund,
            PaymentRefundStatus.SubmittedToProvider,
            $"refund:{refund.Id}:submitted:{requestId}",
            now,
            $"Gửi lệnh hoàn {provider.Code}, request {requestId}, giao dịch gốc {source.Id}",
            null);

        refund.ProviderCode = provider.Code;
        refund.ProviderRequestId = requestId;
        refund.SourceTransactionId = source.Id;
        refund.SubmittedAt = now;
        refund.ProviderAcceptedAt = null;
        refund.ProviderCheckAttempts = 0;
        refund.NextProviderCheckAt = now + UnpaidOrderExpiryRules.ReconcileBackoff(1, _reconcileOptions);
        refund.LastProviderResult = "submitting";
        refund.ReviewRequiredAt = null;

        await SaveAsync(cancellationToken);

        ProviderRefundResult result;

        try
        {
            // Không truyền token của request HTTP: client ngắt giữa chừng không được làm mất kết quả
            result = await provider.RefundAsync(BuildProviderRequest(refund, source, committed), CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gửi lệnh hoàn {RefundId} sang {Provider}: lỗi, kết quả chưa rõ (sẽ đối soát).", refund.Id, provider.Code);
            result = new ProviderRefundResult(ProviderRefundState.Unknown, $"exception {ex.GetType().Name}");
        }

        _logger.LogInformation(
            "Lệnh hoàn {RefundId} ({Provider}, request {RequestId}): {State} ({Reason}).",
            refund.Id,
            provider.Code,
            requestId,
            result.State,
            result.Reason);

        await ApplyProviderResultAsync(refund, result, countsAsCheck: false, CancellationToken.None);
        return ToDto(refund);
    }

    public async Task<PaymentRefundDto> SubmitPayoutAsync(int refundId, IPayoutProvider provider, CancellationToken cancellationToken = default)
    {
        var refund = await GetForUpdateAsync(refundId);
        if (refund.Status != PaymentRefundStatus.Approved)
            throw new ConflictException($"Chỉ chuyển khoản hoàn đã duyệt (hiện tại {refund.Status}).");
        if (refund.RecipientAccountNumber == null || refund.RecipientBankName == null || refund.RecipientAccountName == null)
            throw new BadRequestException("Khoản hoàn chưa có tài khoản nhận của khách.");
        if (!provider.IsConfigured)
            throw new BadRequestException("Nhà cung cấp chuyển tiền chưa được cấu hình.");

        var now = Now();
        var requestId = Guid.NewGuid().ToString("N");
        // ⚙️ Giành quyền gửi: lưu Submitted + mã lệnh TRƯỚC khi gọi (Status là concurrency token: worker chạy song song / Admin hoàn tay
        // cùng lúc → chỉ một bên lưu được, bên kia 409 và không gọi nhà cung cấp)
        await TransitionAsync(refund, PaymentRefundStatus.SubmittedToProvider, $"refund:{refund.Id}:payout:{requestId}", now,
            $"Chuyển hoàn tự động {provider.Code}, lệnh {requestId}", null);
        refund.ProviderCode = provider.Code;
        refund.ProviderRequestId = requestId;
        refund.SubmittedAt = now;
        refund.ProviderAcceptedAt = null;
        refund.ProviderCheckAttempts = 0;
        refund.NextProviderCheckAt = now + UnpaidOrderExpiryRules.ReconcileBackoff(1, _reconcileOptions);
        refund.LastProviderResult = "submitting";
        refund.ReviewRequiredAt = null;
        refund.PayoutBlockedAt = null;
        refund.PayoutBlockedReason = null;
        await SaveAsync(cancellationToken);

        // ⚙️ Đọc lại tài khoản nhận SAU khi giành quyền: khách/nhân viên sửa ngay trước claim (claim chỉ khóa theo Status) thì gửi tài khoản mới,
        // sau claim thì SetRecipientAsync bị chặn (Submitted) → tài khoản gửi đi là tài khoản cuối cùng
        var recipient = (await _refundRepository.GetAllAsync(q => q.AsNoTracking().Where(x => x.Id == refund.Id))).Single();
        (refund.RecipientBankName, refund.RecipientAccountNumber, refund.RecipientAccountName) =
            (recipient.RecipientBankName, recipient.RecipientAccountNumber, recipient.RecipientAccountName);

        ProviderRefundResult result;
        try
        {
            // Nội dung chuyển: ASCII, không dữ liệu cá nhân ngoài số đơn
            result = await provider.CreateAsync(new PayoutRequest(requestId, refund.RecipientBankName!, refund.RecipientAccountNumber!, refund.RecipientAccountName!,
                refund.Amount, refund.Currency, $"Hoan tien don {refund.OrderId.ToString(CultureInfo.InvariantCulture)}"), CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chuyển hoàn {RefundId} qua {Provider}: lỗi, kết quả chưa rõ (sẽ đối soát).", refund.Id, provider.Code);
            result = new ProviderRefundResult(ProviderRefundState.Unknown, $"exception {ex.GetType().Name}");
        }
        _logger.LogInformation("Chuyển hoàn {RefundId} ({Provider}, lệnh {RequestId}): {State} ({Reason}).", refund.Id, provider.Code, requestId, result.State, result.Reason);
        await ApplyProviderResultAsync(refund, result, countsAsCheck: false, CancellationToken.None);
        return ToDto(refund);
    }

    public async Task<PaymentRefundDto> ReconcileWithProviderAsync(int refundId, CancellationToken cancellationToken = default)
    {
        var refund = await GetForUpdateAsync(refundId);

        // Đã có kết quả cuối (hoặc chưa từng gửi cổng): không có gì để đối soát
        if (refund.ProviderRequestId == null ||
            refund.Status is not (PaymentRefundStatus.SubmittedToProvider or PaymentRefundStatus.ProviderAccepted))
        {
            return ToDto(refund);
        }

        // s15v TD1: lệnh chuyển hoàn (chi hộ) → hỏi nhà cung cấp chuyển tiền, không phải cổng thanh toán
        if (_payouts?.Find(refund.ProviderCode) is { } payout)
        {
            ProviderRefundResult payoutResult;
            try
            {
                payoutResult = await payout.GetAsync(refund.ProviderRequestId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Đối soát lệnh chuyển hoàn {RefundId} với {Provider}: lỗi.", refund.Id, payout.Code);
                payoutResult = new ProviderRefundResult(ProviderRefundState.Unknown, $"exception {ex.GetType().Name}");
            }
            await ApplyProviderResultAsync(refund, payoutResult, countsAsCheck: true, cancellationToken);
            return ToDto(refund);
        }

        var provider = _providers.Find(refund.ProviderCode)
            ?? throw new BadRequestException($"Không có adapter cho cổng {refund.ProviderCode}.");

        var source = refund.SourceTransactionId == null
            ? null
            : await _paymentTransactionRepository.GetByIdAsync(refund.SourceTransactionId.Value);

        if (source == null)
            throw new BadRequestException("Không tìm thấy giao dịch gốc của lệnh hoàn.");

        ProviderRefundResult result;

        try
        {
            result = await provider.QueryRefundAsync(
                BuildProviderRequest(refund, source, await CommittedAgainstSourceAsync(refund, source)),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Đối soát lệnh hoàn {RefundId} với {Provider}: lỗi.", refund.Id, provider.Code);
            result = new ProviderRefundResult(ProviderRefundState.Unknown, $"exception {ex.GetType().Name}");
        }

        await ApplyProviderResultAsync(refund, result, countsAsCheck: true, cancellationToken);
        return ToDto(refund);
    }

    public async Task<List<int>> GetDueForProviderCheckAsync(DateTime now, int take = 50)
    {
        var due = await _refundRepository.GetAllAsync(q => q
            .Where(x =>
                x.ProviderRequestId != null &&
                (x.Status == PaymentRefundStatus.SubmittedToProvider || x.Status == PaymentRefundStatus.ProviderAccepted) &&
                (x.NextProviderCheckAt == null || x.NextProviderCheckAt <= now))
            .OrderBy(x => x.NextProviderCheckAt)
            .ThenBy(x => x.Id)
            .Take(Math.Clamp(take, 1, MaxTake)));

        return due.Select(x => x.Id).ToList();
    }

    private ProviderRefundRequest BuildProviderRequest(PaymentRefund refund, PaymentTransaction source, decimal committedBefore) => new()
    {
        RequestId = refund.ProviderRequestId!,
        Transaction = source,
        Amount = refund.Amount,
        Currency = refund.Currency,
        IsFullRefund = committedBefore == 0m && refund.Amount == source.Amount,
        // Nội dung gửi cổng: ASCII, không dữ liệu cá nhân
        Reason = $"Hoan tien yeu cau {refund.Id.ToString(CultureInfo.InvariantCulture)} don {refund.OrderId.ToString(CultureInfo.InvariantCulture)}",
        CreatedBy = ActorUserId() is { } userId ? $"admin-{userId.ToString(CultureInfo.InvariantCulture)}" : "system"
    };

    private async Task ApplyProviderResultAsync(
        PaymentRefund refund,
        ProviderRefundResult result,
        bool countsAsCheck,
        CancellationToken cancellationToken)
    {
        var now = Now();
        var reason = Truncate($"{result.State}: {result.Reason}", 200);
        refund.LastProviderResult = reason;

        switch (result.State)
        {
            case ProviderRefundState.Completed:
            {
                var reference = string.IsNullOrWhiteSpace(result.ProviderReference)
                    ? $"{refund.ProviderCode}:{refund.ProviderRequestId}"
                    : result.ProviderReference.Trim();

                await TransitionAsync(refund, PaymentRefundStatus.Completed, $"refund:{refund.Id}:completed", now, reason, reference);

                refund.ProviderReference = reference;
                refund.CompletedAt = now;
                refund.CompletedByUserId = ActorUserId();
                refund.NextProviderCheckAt = null;

                await ApplyPaymentRefundStatusAsync(refund);
                break;
            }

            case ProviderRefundState.Rejected:
                await TransitionAsync(refund, PaymentRefundStatus.Failed, $"refund:{refund.Id}:failed:{refund.ProviderRequestId}", now, reason, null);

                refund.FailedAt = now;
                refund.FailureReason = Truncate($"{refund.ProviderCode} từ chối: {result.Reason}", 500);
                refund.NextProviderCheckAt = null;
                break;

            case ProviderRefundState.Accepted:
                if (refund.Status == PaymentRefundStatus.SubmittedToProvider)
                {
                    await TransitionAsync(refund, PaymentRefundStatus.ProviderAccepted, $"refund:{refund.Id}:accepted:{refund.ProviderRequestId}", now, reason, null);
                    refund.ProviderAcceptedAt = now;
                }

                ScheduleNextCheck(refund, now, countsAsCheck);
                break;

            default:
                ScheduleNextCheck(refund, now, countsAsCheck);
                break;
        }

        try
        {
            await SaveAsync(cancellationToken);
        }
        catch (ConflictException)
        {
            // Nơi khác (worker/admin) vừa ghi kết quả: lệnh vẫn ở trạng thái đã lưu, đối soát lần sau đọc lại
            _logger.LogWarning(
                "Lệnh hoàn {RefundId}: không lưu được kết quả {Reason} do cập nhật đồng thời.",
                refund.Id,
                reason);
            throw;
        }
    }

    private void ScheduleNextCheck(PaymentRefund refund, DateTime now, bool countsAsCheck)
    {
        if (!countsAsCheck)
        {
            refund.NextProviderCheckAt = now + UnpaidOrderExpiryRules.ReconcileBackoff(1, _reconcileOptions);
            return;
        }

        refund.ProviderCheckAttempts++;
        refund.NextProviderCheckAt = now + UnpaidOrderExpiryRules.ReconcileBackoff(refund.ProviderCheckAttempts, _reconcileOptions);

        if (refund.ReviewRequiredAt == null &&
            refund.ProviderCheckAttempts >= Math.Max(1, _reconcileOptions.ReconcileReviewAfterAttempts))
        {
            refund.ReviewRequiredAt = now;
            _logger.LogError(
                "Lệnh hoàn {RefundId} ({Provider}) chưa có kết quả sau {Attempts} lần đối soát: cần admin kiểm tra ở cổng merchant ({Last}).",
                refund.Id,
                refund.ProviderCode,
                refund.ProviderCheckAttempts,
                refund.LastProviderResult);
        }
    }

    // Giao dịch thanh toán gốc của nghĩa vụ: giao dịch thừa/trùng ghi sẵn trên nghĩa vụ, còn lại là giao dịch
    // đã thu tiền của payment (mang mã giao dịch cổng ghi trên payment)
    private async Task<PaymentTransaction?> ResolveSourceTransactionAsync(PaymentRefund refund, Payment payment)
    {
        var id = refund.SourceTransactionId ?? refund.PaymentTransactionId;

        if (id != null)
        {
            var transaction = await _paymentTransactionRepository.GetByIdAsync(id.Value);
            return transaction != null && transaction.PaymentId == payment.Id && transaction.PaymentStatus == PaymentStatus.Paid
                ? transaction
                : null;
        }

        var paid = await _paymentTransactionRepository.GetAllAsync(q => q.Where(x =>
            x.PaymentId == payment.Id &&
            x.PaymentStatus == PaymentStatus.Paid));

        var main = paid
            .Where(x => !string.IsNullOrEmpty(payment.ProviderTransactionId) && x.ProviderTransactionId == payment.ProviderTransactionId)
            .ToList();

        if (main.Count == 1)
            return main[0];

        return paid.Count == 1 ? paid[0] : null;
    }

    // Tổng các nghĩa vụ KHÁC đã gửi cổng / đã hoàn trên cùng giao dịch gốc (gồm hoàn thủ công đã Completed)
    private async Task<decimal> CommittedAgainstSourceAsync(PaymentRefund refund, PaymentTransaction source)
    {
        var sourceIsPaymentLevel = refund.PaymentTransactionId == null;

        var others = await _refundRepository.GetAllAsync(q => q.Where(x =>
            x.Id != refund.Id &&
            x.PaymentId == refund.PaymentId &&
            (x.Status == PaymentRefundStatus.SubmittedToProvider ||
             x.Status == PaymentRefundStatus.ProviderAccepted ||
             x.Status == PaymentRefundStatus.Completed)));

        return others
            .Where(x => x.SourceTransactionId != null
                ? x.SourceTransactionId == source.Id
                : x.Status == PaymentRefundStatus.Completed &&
                  (x.PaymentTransactionId == source.Id || (sourceIsPaymentLevel && x.PaymentTransactionId == null)))
            .Sum(x => x.Amount);
    }

    private static string Truncate(string value, int max) => value.Length > max ? value[..max] : value;

    private async Task AddRefundAsync(PaymentRefund refund)
    {
        var now = Now();

        refund.Status = PaymentRefundStatus.Pending;
        refund.CreatedAt = now;

        await _refundRepository.AddAsync(refund);

        await _eventRepository.AddAsync(new PaymentRefundEvent
        {
            PaymentRefund = refund,
            FromStatus = null,
            ToStatus = PaymentRefundStatus.Pending,
            Amount = refund.Amount,
            Currency = refund.Currency,
            IdempotencyKey = $"{refund.IdempotencyKey}:created",
            Note = refund.Note,
            OccurredAt = now,
            RecordedAt = now,
            ActorUserId = ActorUserId()
        });

        // Lưu cùng lần SaveChanges của caller (cùng transaction với nghĩa vụ)
        _domainEvents.Add(new RefundObligationCreated(refund.OrderId, refund.Amount, refund.Currency, refund.Reason));
    }

    // IPN (ẩn danh) và worker không có người dùng: CurrentUserService ném lỗi khi đọc → null
    private int? ActorUserId()
    {
        try
        {
            var userId = _currentUserService.UserId;
            return userId == 0 ? null : userId;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Chuyển trạng thái theo state machine + ghi event. Event trùng key: request lặp → 409.
    private async Task TransitionAsync(
        PaymentRefund refund,
        PaymentRefundStatus to,
        string eventKey,
        DateTime occurredAt,
        string? note,
        string? providerReference)
    {
        if (!PaymentRefundStateMachine.CanMove(refund.Status, to))
        {
            throw new ConflictException(
                $"Không thể chuyển yêu cầu hoàn tiền từ {refund.Status} sang {to}.");
        }

        var duplicate = await _eventRepository.GetAllAsync(q => q.Where(x => x.IdempotencyKey == eventKey));
        if (duplicate.Count > 0)
            throw new ConflictException("Thao tác hoàn tiền này đã được ghi nhận.");

        await _eventRepository.AddAsync(new PaymentRefundEvent
        {
            PaymentRefundId = refund.Id,
            FromStatus = refund.Status,
            ToStatus = to,
            Amount = refund.Amount,
            Currency = refund.Currency,
            IdempotencyKey = eventKey,
            ProviderReference = providerReference,
            Note = note,
            OccurredAt = occurredAt,
            RecordedAt = Now(),
            ActorUserId = ActorUserId()
        });

        refund.Status = to;
    }

    // Payment/order Refunded khi tổng đã hoàn thành công = số đã thu; ít hơn → PartiallyRefunded.
    // Giao dịch trùng/số tiền cũ chỉ đánh dấu giao dịch đó (tiền thừa, không phải tiền của đơn).
    private async Task ApplyPaymentRefundStatusAsync(PaymentRefund refund)
    {
        if (refund.PaymentTransactionId != null)
        {
            var transaction = await _paymentTransactionRepository.GetByIdAsync(refund.PaymentTransactionId.Value);
            if (transaction != null)
                transaction.PaymentStatus = PaymentStatus.Refunded;
        }

        if (!PaymentRefundStatusRules.CountsAgainstPayment(refund.Reason))
            return;

        var payment = await _paymentRepository.GetByIdAsync(refund.PaymentId);
        if (payment == null)
            return;

        var completed = (await _refundRepository.GetAllAsync(q => q.Where(x =>
                x.PaymentId == payment.Id &&
                x.Id != refund.Id &&
                x.Status == PaymentRefundStatus.Completed)))
            .Where(x => PaymentRefundStatusRules.CountsAgainstPayment(x.Reason))
            .Sum(x => x.Amount) + refund.Amount;

        payment.PaymentStatus = PaymentRefundStatusRules.ForPayment(payment.Amount, completed);

        // P5: hoàn khoản thu after-sale không phải hoàn tiền của đơn: đơn giữ nguyên trạng thái thanh toán
        if (payment.AfterSaleId != null)
            return;

        var orderPayments = await _paymentRepository.GetAllAsync(q => q.Where(x => x.OrderId == refund.OrderId && x.AfterSaleId == null));
        var status = PaymentRefundStatusRules.ForOrder(orderPayments
            .Select(x => x.Id == payment.Id ? payment.PaymentStatus : x.PaymentStatus)
            .ToList());

        var order = await _orderRepository.GetByIdAsync(refund.OrderId);
        if (order != null && status != null)
            order.PaymentStatus = status.Value;
    }

    private async Task<PaymentRefund> GetForUpdateAsync(int refundId) =>
        await _refundRepository.GetByIdAsync(refundId)
        ?? throw new NotFoundException("Không tìm thấy yêu cầu hoàn tiền.");

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException != null)
        {
            // Trạng thái vừa bị người khác đổi, hoặc event cùng key vừa được ghi (unique index)
            throw new ConflictException("Yêu cầu hoàn tiền vừa được xử lý ở nơi khác, vui lòng tải lại.");
        }
    }

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;

    private static PaymentRefundDto ToDto(PaymentRefund x) => new()
    {
        Id = x.Id,
        PaymentId = x.PaymentId,
        OrderId = x.OrderId,
        PaymentTransactionId = x.PaymentTransactionId,
        AfterSaleId = x.AfterSaleId,
        OrderItemId = x.OrderItemId,
        RefundedQuantity = x.RefundedQuantity,
        Amount = x.Amount,
        ProductAmount = x.ProductAmount,
        ShippingAmount = x.ShippingAmount,
        OtherAmount = x.OtherAmount,
        Currency = x.Currency,
        Reason = x.Reason,
        Status = x.Status,
        ProviderReference = x.ProviderReference,
        Note = x.Note,
        FailureReason = x.FailureReason,
        CreatedAt = x.CreatedAt,
        ApprovedAt = x.ApprovedAt,
        SubmittedAt = x.SubmittedAt,
        ProviderAcceptedAt = x.ProviderAcceptedAt,
        FailedAt = x.FailedAt,
        CompletedAt = x.CompletedAt,
        CompletedByUserId = x.CompletedByUserId,
        ProviderCode = x.ProviderCode,
        ProviderRequestId = x.ProviderRequestId,
        SourceTransactionId = x.SourceTransactionId,
        ProviderCheckAttempts = x.ProviderCheckAttempts,
        NextProviderCheckAt = x.NextProviderCheckAt,
        LastProviderResult = x.LastProviderResult,
        ReviewRequiredAt = x.ReviewRequiredAt,
        RecipientBankName = x.RecipientBankName,
        RecipientAccountNumber = x.RecipientAccountNumber,
        RecipientAccountName = x.RecipientAccountName,
        PayoutBlockedAt = x.PayoutBlockedAt,
        PayoutBlockedReason = x.PayoutBlockedReason
    };
}

// s15v HT3: một luật cho tài khoản nhận hoàn của khách (quầy trả hàng, trả khoản hoàn tại quầy, chuyển tự động)
public sealed record RefundRecipient(string BankName, string AccountNumber, string AccountName);

public static class RefundRecipientRules
{
    public static RefundRecipient Normalize(string? bankName, string? accountNumber, string? accountName)
    {
        var bank = bankName?.Trim();
        var number = accountNumber?.Replace(" ", "").Trim();
        var name = accountName?.Trim();
        if (string.IsNullOrEmpty(bank) || string.IsNullOrEmpty(number) || string.IsNullOrEmpty(name))
            throw new BadRequestException("Hoàn chuyển khoản cần ngân hàng, số tài khoản và tên chủ tài khoản của khách.");
        if (number.Length is < 6 or > 30 || !number.All(char.IsDigit))
            throw new BadRequestException("Số tài khoản nhận hoàn không hợp lệ.");
        if (bank.Length > 100 || name.Length > 100)
            throw new BadRequestException("Tên ngân hàng / chủ tài khoản tối đa 100 ký tự.");
        return new RefundRecipient(bank, number, name);
    }

    // Đổi tài khoản nhận chỉ khi chưa có lệnh chuyển đang đi / đã xong (đã gửi cổng thì sửa sẽ không khớp lệnh đã gửi)
    public static bool CanChange(PaymentRefundStatus status) =>
        status is PaymentRefundStatus.Pending or PaymentRefundStatus.Approved or PaymentRefundStatus.Failed;

    // 2026-11-06 (COD, design/cod.md §2.6): khoản hoàn của thanh toán không có API hoàn về giao dịch gốc (COD…) và không trả tiền mặt
    // tại quầy → phải chuyển khoản, cần tài khoản nhận; hỏi khách khi chưa có và còn đổi được
    public static bool NeedsBankAccount(bool hasRefundApi, bool cashAtCounter, PaymentRefundStatus status, bool hasRecipient) =>
        !hasRefundApi && !cashAtCounter && CanChange(status) && !hasRecipient;

    // Hiển thị cho khách: ngân hàng + 4 số cuối
    public static string? Masked(string? bankName, string? accountNumber) =>
        bankName == null || accountNumber == null ? null : $"{bankName} ****{accountNumber[^Math.Min(4, accountNumber.Length)..]}";
}
