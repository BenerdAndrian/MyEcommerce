using Microsoft.EntityFrameworkCore;
using es;
using Microsoft.Extensions.Options;

// Kết quả xử lý callback của cổng (endpoint của từng cổng đổi sang định dạng phản hồi riêng)
public enum PaymentCallbackOutcome
{
    // Đã ghi nhận kết quả (thành công, thất bại hoặc tiền cần hoàn)
    Confirmed,
    // Đã xử lý trước đó (callback lặp, hoặc giao dịch thêm cho payment đã trả → nghĩa vụ hoàn)
    AlreadyProcessed,
    InvalidSignature,
    TransactionNotFound,
    AmountMismatch,
    NotConfigured,
    // Xung đột ghi đồng thời: cổng nên gửi lại
    RetryLater
}

public class PaymentReturnStatus
{
    public bool IsSignatureValid { get; set; }
    public int? OrderId { get; set; }
    public int? AfterSaleId { get; set; }
    // Trạng thái theo DB (chỉ callback server-to-server có chữ ký mới cập nhật được)
    public PaymentStatus? PaymentStatus { get; set; }
    public string? ProviderResponseCode { get; set; }
}

// Kết quả đối soát (truy vấn cổng) của 1 payment
public enum PaymentReconcileOutcome
{
    // Không giao dịch nào đã thanh toán (thất bại, không tìm thấy, link hết hạn chưa hoàn tất, không có giao dịch Pending)
    NotPaid,
    // Có giao dịch thành công: đã ghi nhận như callback hợp lệ
    Paid,
    // Timeout/lỗi mạng/sai chữ ký/mã chưa rõ → bỏ qua lượt này, thử lại lượt sau
    Unknown
}

// Reason: lý do ngắn (không chứa secret/chữ ký) để ghi lên payment và cho admin xem
public sealed record PaymentReconcileResult(PaymentReconcileOutcome Outcome, string Reason);

// Payment online còn chờ đối soát (admin theo dõi / xử lý thủ công)
public class PaymentReconciliationItemDto
{
    public int OrderId { get; set; }
    public int PaymentId { get; set; }
    // Khoản thu after-sale (null = payment của đơn)
    public int? AfterSaleId { get; set; }
    public PaymentPurpose Purpose { get; set; }
    public string? ProviderCode { get; set; }
    public decimal Amount { get; set; }
    public DateTime? PaymentExpiresAt { get; set; }
    public int ReconcileAttempts { get; set; }
    public string? LastReconcileResult { get; set; }
    public DateTime? NextReconcileAt { get; set; }
    public DateTime? ReconcileReviewRequiredAt { get; set; }
    public List<int> PendingTransactionIds { get; set; } = [];
}

// Nghiệp vụ thanh toán online, không phụ thuộc cổng: tạo giao dịch + link, ghi nhận kết quả đã xác thực
// (callback có chữ ký hoặc truy vấn cổng) theo luật idempotency, nghĩa vụ hoàn tiền khi tiền thừa/sai,
// đối soát trước khi hủy đơn quá hạn và cho khoản thu after-sale.
public interface IOnlinePaymentService
{
    // Tạo link thanh toán cho payment Pending của order (mỗi lần tạo = 1 PaymentTransaction)
    Task<string> CreatePaymentUrlAsync(int orderId, string clientIp);

    // Link thanh toán khoản thu thêm của after-sale (chênh lệch đổi hàng / phí ship nhận lại hàng)
    Task<string> CreateAfterSalePaymentUrlAsync(int afterSaleId, string clientIp);

    // Callback server-to-server của cổng: nguồn xác nhận thanh toán
    Task<PaymentCallbackOutcome> HandleCallbackAsync(string providerCode, IEnumerable<KeyValuePair<string, string>> parameters);

    // Redirect của trình duyệt: chỉ đọc trạng thái trong DB, không xác nhận thanh toán
    Task<PaymentReturnStatus> GetReturnStatusAsync(string providerCode, IEnumerable<KeyValuePair<string, string>> parameters);

    // Truy vấn cổng các giao dịch Pending của đơn trước khi hủy vì quá hạn thanh toán (policy 19)
    Task<PaymentReconcileResult> ReconcileBeforeExpiryAsync(
        int orderId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    // Payment còn chờ đối soát (đơn quá hạn chưa hủy được, khoản thu after-sale chưa rõ)
    Task<List<PaymentReconciliationItemDto>> GetReconciliationQueueAsync(
        bool reviewOnly,
        CancellationToken cancellationToken = default);

    // Truy vấn cổng các giao dịch Pending có link đã hết hạn của 1 khoản thu after-sale:
    // Paid → ghi nhận như callback; NotPaid → giao dịch Failed (khách trả lại được); Unknown → backoff + review.
    Task<PaymentReconcileResult> ReconcileAfterSalePaymentAsync(
        int paymentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<List<int>> GetAfterSalePaymentIdsDueForReconcileAsync(DateTime utcNow);

    // Luật 65: Admin xác nhận đã thấy tiền trên cổng (mã giao dịch của cổng) → ghi nhận đúng như callback thành công
    // (idempotent; tiền về sau khi đơn hủy / khoản đã đóng / trùng → nghĩa vụ hoàn). Caller kiểm điều kiện + số tiền.
    Task<PaymentCallbackOutcome> RecordConfirmedPaymentAsync(int transactionId, string providerTransactionNo);
}

public class OnlinePaymentService : IOnlinePaymentService
{
    private readonly IPaymentProviderRegistry _providers;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<OnlinePaymentService> _logger;
    private readonly IPaymentRefundService _paymentRefundService;
    private readonly UnpaidOrderOptions _reconcileOptions;

    // 2026-11-01: module after-sales cập nhật khoản thu trước khi mở link (vd. báo lại phí gửi hàng đổi quá hạn) — Payments không biết chi tiết
    private readonly IEnumerable<IAfterSalePaymentPreparer> _afterSalePreparers;
    private readonly IAfterSalePaymentPolicy? _afterSalePaymentPolicy;

    public OnlinePaymentService(
        IPaymentProviderRegistry providers,
        IPaymentRepository paymentRepository,
        IPaymentMethodRepository paymentMethodRepository,
        IPaymentTransactionRepository paymentTransactionRepository,
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        ILogger<OnlinePaymentService> logger,
        IPaymentRefundService paymentRefundService,
        IOptions<UnpaidOrderOptions> reconcileOptions,
        IEnumerable<IAfterSalePaymentPreparer>? afterSalePreparers = null,
        IAfterSalePaymentPolicy? afterSalePaymentPolicy = null)
    {
        _afterSalePreparers = afterSalePreparers ?? [];
        _afterSalePaymentPolicy = afterSalePaymentPolicy;
        _providers = providers;
        _paymentRepository = paymentRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _paymentTransactionRepository = paymentTransactionRepository;
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _logger = logger;
        _paymentRefundService = paymentRefundService;
        _reconcileOptions = reconcileOptions.Value;
    }

    // Làm tròn giây: CreatedAt của giao dịch tái tạo đúng thời điểm tạo link (truy vấn cổng gửi lại mốc này)
    private static DateTime UtcNowSeconds()
    {
        var utcNow = DateTime.UtcNow;
        return utcNow.AddTicks(-(utcNow.Ticks % TimeSpan.TicksPerSecond));
    }

    private async Task<IPaymentProvider?> ProviderForAsync(Payment payment)
    {
        var method = await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId);
        return _providers.Find(method?.PaymentCode);
    }

    // Callback và redirect chỉ đọc khoản thanh toán thuộc đúng cổng đã xác thực chữ ký.
    private async Task<Payment?> PaymentForProviderAsync(PaymentTransaction transaction, string providerCode)
    {
        var payment = await _paymentRepository.GetByIdAsync(transaction.PaymentId);
        return payment != null && (await ProviderForAsync(payment))?.Code == providerCode ? payment : null;
    }

    // =========================================================
    // CREATE PAYMENT LINK
    // =========================================================

    public async Task<string> CreatePaymentUrlAsync(int orderId, string clientIp)
    {
        var payment =
            await _paymentRepository.GetPaymentByOrderId(orderId)
            ?? throw new NotFoundException("Không tìm thấy thông tin thanh toán của đơn hàng.");

        var provider =
            await ProviderForAsync(payment)
            ?? throw new BadRequestException("Phương thức thanh toán của đơn không thanh toán online.");

        if (!provider.IsConfigured)
            throw new BadRequestException($"Cổng thanh toán {provider.Code} chưa được cấu hình.");

        if (payment.PaymentStatus == PaymentStatus.Paid)
            throw new BadRequestException("Đơn hàng đã được thanh toán.");

        var order =
            await _orderRepository.GetByIdAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != _currentUserService.UserId)
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");

        if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled)
            throw new BadRequestException("Đơn hàng đã bị hủy.");

        var utcNow = UtcNowSeconds();

        // Hạn thanh toán chốt lúc đặt (policy 8): quá hạn thì không cấp link mới
        if (order.PaymentExpiresAt.HasValue && utcNow >= order.PaymentExpiresAt.Value)
            throw new BadRequestException("Đơn hàng đã quá hạn thanh toán.");

        if (provider.ValidateAmount(payment.Amount, order.Currency) is { } invalid)
            throw new BadRequestException(invalid);

        var transaction = await AddPendingTransactionAsync(payment, utcNow);

        // Link không sống lâu hơn hạn thanh toán của đơn
        var expireUtc = utcNow.AddMinutes(provider.LinkLifetimeMinutes);
        if (order.PaymentExpiresAt.HasValue && order.PaymentExpiresAt.Value < expireUtc)
            expireUtc = order.PaymentExpiresAt.Value;

        return provider.BuildPaymentLink(new PaymentLinkRequest(
            transaction, payment.Amount, order.Currency, $"Thanh toan don hang {orderId}", clientIp, utcNow, expireUtc));
    }

    public async Task<string> CreateAfterSalePaymentUrlAsync(int afterSaleId, string clientIp)
    {
        var open = (await _paymentRepository.GetAfterSalePaymentsAsync(afterSaleId))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending)
            .ToList();

        if (open.Count == 0)
            throw new BadRequestException("Yêu cầu after-sale không có khoản cần thanh toán.");

        var order = await _orderRepository.GetByIdAsync(open[0].OrderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != _currentUserService.UserId)
            throw new ForbiddenException("Yêu cầu after-sale không thuộc về bạn.");

        // Chỉ khoản còn hiệu lực (đúng trạng thái nghiệp vụ, đúng số tiền đã chốt) mới được mở phiên thanh toán
        var due = await FirstCollectibleAsync(open);

        var provider =
            await ProviderForAsync(due)
            ?? throw new BadRequestException("Khoản thu after-sale không thanh toán online.");

        if (!provider.IsConfigured)
            throw new BadRequestException($"Cổng thanh toán {provider.Code} chưa được cấu hình.");

        foreach (var preparer in _afterSalePreparers)
            await preparer.PrepareAsync(afterSaleId, CancellationToken.None);
        due = (await _paymentRepository.GetAfterSalePaymentsAsync(afterSaleId)).Single(x => x.Id == due.Id);

        if (due.PaymentStatus != PaymentStatus.Pending)
            throw new BadRequestException("Khoản này đã được thanh toán.");

        // Báo lại phí vừa đổi số tiền: kiểm lại với số vừa chốt
        await FirstCollectibleAsync([due]);

        if (provider.ValidateAmount(due.Amount, order.Currency) is { } invalid)
            throw new BadRequestException(invalid);

        var utcNow = UtcNowSeconds();

        // Không mở giao dịch mới khi giao dịch trước chưa có kết quả: link còn hiệu lực → dùng link đó;
        // link hết hạn → truy vấn cổng trước (đã trả → không thu lại; chưa rõ → chờ đối soát)
        var pending = (await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(due.Id))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending)
            .ToList();

        if (pending.Any(x => x.CreatedAt.AddMinutes(provider.LinkLifetimeMinutes) > utcNow))
            throw new BadRequestException("Đang có link thanh toán còn hiệu lực cho khoản này, vui lòng dùng link đó hoặc chờ hết hạn.");

        if (pending.Count > 0)
        {
            var result = await ReconcileAfterSalePaymentAsync(due.Id, utcNow);

            if (result.Outcome == PaymentReconcileOutcome.Paid)
                throw new BadRequestException("Khoản này đã được thanh toán.");

            if (result.Outcome == PaymentReconcileOutcome.Unknown)
                throw new BadRequestException("Chưa xác minh được giao dịch trước với cổng thanh toán, vui lòng thử lại sau.");

            _unitOfWork.ClearChangeTracker();
        }

        var payment = await _paymentRepository.GetByIdAsync(due.Id)
            ?? throw new NotFoundException("Không tìm thấy khoản thanh toán.");

        if (payment.PaymentStatus != PaymentStatus.Pending)
            throw new BadRequestException("Khoản này đã được thanh toán.");

        var transaction = await AddPendingTransactionAsync(payment, utcNow);

        return provider.BuildPaymentLink(new PaymentLinkRequest(
            transaction,
            payment.Amount,
            order.Currency,
            $"Thanh toan after-sale {afterSaleId}",
            clientIp,
            utcNow,
            utcNow.AddMinutes(provider.LinkLifetimeMinutes)));
    }

    private async Task<string?> WhyNotCollectibleAsync(Payment payment) =>
        _afterSalePaymentPolicy == null ? null : await _afterSalePaymentPolicy.WhyNotCollectibleAsync(payment, CancellationToken.None);

    private async Task<Payment> FirstCollectibleAsync(IReadOnlyList<Payment> payments)
    {
        string? firstReason = null;

        foreach (var payment in payments)
        {
            var reason = await WhyNotCollectibleAsync(payment);
            if (reason == null)
                return payment;
            firstReason ??= reason;
        }

        throw new BadRequestException(firstReason!);
    }

    private async Task<PaymentTransaction> AddPendingTransactionAsync(Payment payment, DateTime utcNow)
    {
        var transaction = new PaymentTransaction
        {
            PaymentId = payment.Id,
            PaymentStatus = PaymentStatus.Pending,
            Amount = payment.Amount,
            CreatedAt = utcNow
        };

        await _paymentTransactionRepository.AddAsync(transaction);
        await _unitOfWork.SaveChangesAsync();
        return transaction;
    }

    // =========================================================
    // CALLBACK (server-to-server)
    // =========================================================

    public async Task<PaymentCallbackOutcome> HandleCallbackAsync(
        string providerCode,
        IEnumerable<KeyValuePair<string, string>> parameters)
    {
        try
        {
            return await HandleCallbackCoreAsync(providerCode, parameters);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Payment/giao dịch vừa bị tiến trình khác đổi (job hủy đơn quá hạn, callback lặp đồng thời):
            // không ghi gì; cổng gửi lại, lần sau xử lý trên trạng thái mới (đơn đã hủy → nghĩa vụ hoàn tiền)
            _logger.LogWarning("{Provider} callback: xung đột cập nhật payment, yêu cầu cổng gửi lại.", providerCode);
            return PaymentCallbackOutcome.RetryLater;
        }
    }

    private async Task<PaymentCallbackOutcome> HandleCallbackCoreAsync(
        string providerCode,
        IEnumerable<KeyValuePair<string, string>> parameters)
    {
        var provider = _providers.Find(providerCode);

        if (provider == null || !provider.IsConfigured)
            return PaymentCallbackOutcome.NotConfigured;

        var callback = provider.ParseCallback(parameters.ToList());

        if (!callback.IsAuthentic)
            return PaymentCallbackOutcome.InvalidSignature;

        if (callback.TransactionId is not { } transactionId)
            return PaymentCallbackOutcome.TransactionNotFound;

        var transaction = await _paymentTransactionRepository.GetByIdAsync(transactionId);

        if (transaction == null)
            return PaymentCallbackOutcome.TransactionNotFound;

        // Giao dịch phải thuộc payment của chính cổng gửi callback
        if (await PaymentForProviderAsync(transaction, provider.Code) == null)
            return PaymentCallbackOutcome.TransactionNotFound;

        if (callback.Amount != transaction.Amount)
            return PaymentCallbackOutcome.AmountMismatch;

        return await ApplyProviderResultAsync(
            transaction,
            callback.IsSuccess,
            callback.ProviderTransactionNo,
            provider.Code);
    }

    // Ghi kết quả đã xác thực (callback có chữ ký hoặc truy vấn cổng có chữ ký) lên giao dịch/payment/order.
    // Dùng chung để đối soát theo đúng luật idempotency và nghĩa vụ hoàn tiền của callback.
    private async Task<PaymentCallbackOutcome> ApplyProviderResultAsync(
        PaymentTransaction transaction,
        bool isSuccess,
        string? providerTransactionNo,
        string providerCode)
    {
        var transactionId = transaction.Id;
        var keyPrefix = providerCode.ToLowerInvariant();

        // Đã xử lý: Paid, hoặc Failed mà lần này cũng báo lỗi (callback gửi lại)
        if (transaction.PaymentStatus == PaymentStatus.Paid ||
            (transaction.PaymentStatus != PaymentStatus.Pending && !isSuccess))
        {
            return PaymentCallbackOutcome.AlreadyProcessed;
        }

        // Còn lại: Pending, hoặc Failed (đã bị vô hiệu / báo lỗi trước) nhưng giờ báo thành công:
        // cổng đã thu tiền nên phải ghi nhận, không được bỏ qua

        var payment =
            await _paymentRepository.GetByIdAsync(transaction.PaymentId);

        if (payment == null)
            return PaymentCallbackOutcome.TransactionNotFound;

        transaction.ProviderTransactionId = providerTransactionNo;

        if (!isSuccess)
        {
            // Giao dịch lỗi/hủy: payment vẫn Pending để khách thanh toán lại
            transaction.PaymentStatus = PaymentStatus.Failed;

            await _unitOfWork.SaveChangesAsync();

            return PaymentCallbackOutcome.Confirmed;
        }

        // Link cũ mang số tiền khác tổng hiện tại (đơn đã đổi địa chỉ/tổng tiền): ghi nhận tiền
        // đã thu để hoàn, không đánh dấu order đã thanh toán với số tiền sai
        if (transaction.Amount != payment.Amount)
        {
            transaction.PaymentStatus = PaymentStatus.Paid;

            _logger.LogWarning(
                "{Provider}: giao dịch {TxnRef} ({TransactionNo}) thanh toán {Paid} nhưng payment {PaymentId} hiện là {Expected}; cần hoàn tiền.",
                providerCode,
                transactionId,
                providerTransactionNo,
                transaction.Amount,
                payment.Id,
                payment.Amount);

            await _paymentRefundService.AddObligationAsync(
                payment,
                transaction,
                transaction.Amount,
                await OrderCurrencyAsync(payment.OrderId),
                PaymentRefundReason.SupersededAmount,
                $"{keyPrefix}:superseded:txn:{transaction.Id}");

            await _unitOfWork.SaveChangesAsync();

            return PaymentCallbackOutcome.Confirmed;
        }

        // P5: kể cả khoản đã hoàn (một phần): không được ghi đè về Paid làm mất dấu lần hoàn trước
        if (payment.PaymentStatus is PaymentStatus.Paid or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
        {
            // Đã có giao dịch khác thanh toán thành công: tiền lần này cần hoàn
            transaction.PaymentStatus = PaymentStatus.Paid;

            _logger.LogWarning(
                "{Provider}: payment {PaymentId} đã Paid nhưng nhận thêm giao dịch thành công {TxnRef} ({TransactionNo}); cần hoàn tiền.",
                providerCode,
                payment.Id,
                transactionId,
                providerTransactionNo);

            await _paymentRefundService.AddObligationAsync(
                payment,
                transaction,
                transaction.Amount,
                await OrderCurrencyAsync(payment.OrderId),
                PaymentRefundReason.DuplicatePayment,
                $"{keyPrefix}:duplicate:txn:{transaction.Id}");

            await _unitOfWork.SaveChangesAsync();

            return PaymentCallbackOutcome.AlreadyProcessed;
        }

        // P5: khoản after-sale hết hiệu lực (đã miễn / đóng, sai trạng thái nghiệp vụ, sai số tiền đã chốt) mà cổng đã thu: tiền thừa, nghĩa vụ hoàn.
        // Khoản để Cancelled: không tính là đã thu của yêu cầu (quyết toán thu dư không hoàn lần hai); dấu tiền nằm ở giao dịch + khoản hoàn
        var notCollectible = payment.AfterSaleId == null
            ? null
            : payment.PaymentStatus == PaymentStatus.Cancelled
                ? "khoản đã được miễn hoặc đã đóng"
                : await WhyNotCollectibleAsync(payment);

        if (notCollectible != null)
        {
            transaction.PaymentStatus = PaymentStatus.Paid;
            payment.PaymentStatus = PaymentStatus.Cancelled;

            _logger.LogWarning(
                "{Provider}: khoản thu after-sale {PaymentId} hết hiệu lực ({Reason}) nhưng thanh toán thành công ({TransactionNo}); cần hoàn tiền.",
                providerCode,
                payment.Id,
                notCollectible,
                providerTransactionNo);

            await _paymentRefundService.AddObligationAsync(
                payment,
                transaction,
                transaction.Amount,
                await OrderCurrencyAsync(payment.OrderId),
                PaymentRefundReason.PaymentAfterCancellation,
                $"{keyPrefix}:after-cancel:txn:{transaction.Id}");

            await _unitOfWork.SaveChangesAsync();

            return PaymentCallbackOutcome.Confirmed;
        }

        transaction.PaymentStatus = PaymentStatus.Paid;

        payment.PaymentStatus = PaymentStatus.Paid;
        payment.PaidAt = DateTime.UtcNow;
        payment.ProviderTransactionId = providerTransactionNo;

        // Khoản thu after-sale: không đổi trạng thái thanh toán của đơn gốc (after-sale đọc payment này)
        var order = payment.AfterSaleId == null
            ? await _orderRepository.GetByIdAsync(payment.OrderId)
            : null;

        if (order != null)
        {
            order.PaymentStatus = PaymentStatus.Paid;
            order.UpdatedAt = DateTime.UtcNow;

            if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled)
            {
                _logger.LogWarning(
                    "{Provider}: order {OrderId} đã hủy nhưng thanh toán thành công ({TransactionNo}); cần hoàn tiền.",
                    providerCode,
                    order.Id,
                    providerTransactionNo);

                await _paymentRefundService.AddObligationAsync(
                    payment,
                    transaction,
                    transaction.Amount,
                    order.Currency,
                    PaymentRefundReason.PaymentAfterCancellation,
                    $"{keyPrefix}:after-cancel:txn:{transaction.Id}");
            }
        }

        await _unitOfWork.SaveChangesAsync();

        return PaymentCallbackOutcome.Confirmed;
    }

    public async Task<PaymentCallbackOutcome> RecordConfirmedPaymentAsync(int transactionId, string providerTransactionNo)
    {
        var transaction = await _paymentTransactionRepository.GetByIdAsync(transactionId)
            ?? throw new NotFoundException("Không tìm thấy giao dịch.");
        var payment = await _paymentRepository.GetByIdAsync(transaction.PaymentId)
            ?? throw new NotFoundException("Không tìm thấy khoản thanh toán.");
        var provider = await ProviderForAsync(payment)
            ?? throw new BadRequestException("Khoản này không thanh toán qua cổng online.");
        return await ApplyProviderResultAsync(transaction, isSuccess: true, providerTransactionNo, provider.Code);
    }

    // =========================================================
    // RECONCILE (truy vấn cổng)
    // =========================================================
    //
    // Callback có thể tới trễ: trước khi hủy đơn quá hạn / khi khoản thu after-sale chưa có kết quả, hỏi cổng
    // từng giao dịch Pending. Paid đúng số tiền → ghi nhận như callback; NotPaid → chưa thanh toán;
    // còn lại (timeout, sai chữ ký, mã lạ, sai số tiền, xung đột ghi) → Unknown, không kết luận.
    // Không chạy trong DB transaction của caller (gọi HTTP).

    public async Task<PaymentReconcileResult> ReconcileBeforeExpiryAsync(
        int orderId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);

        if (payment == null)
            return NotPaid("no payment");

        var provider = await ProviderForAsync(payment);

        if (provider == null)
            return NotPaid("not an online payment provider");

        var pending = (await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending)
            .OrderBy(x => x.Id)
            .ToList();

        if (pending.Count == 0)
            return NotPaid($"no pending {provider.Code} transaction");

        if (!provider.IsConfigured)
        {
            // Có link đang Pending nhưng không hỏi được → không hủy mù
            _logger.LogWarning("{Provider} chưa cấu hình: không đối soát được đơn {OrderId}, hoãn hủy.", provider.Code, orderId);
            return Unknown($"{provider.Code} not configured");
        }

        var paymentExpiresAt = (await _orderRepository.GetByIdAsync(orderId))?.PaymentExpiresAt;

        var results = new List<(int TxnRef, PaymentReconcileResult Result)>();

        foreach (var transaction in pending)
        {
            results.Add((transaction.Id,
                await ReconcileTransactionAsync(provider, transaction, paymentExpiresAt, utcNow, cancellationToken)));
        }

        // Paid thắng; còn giao dịch chưa rõ thì Unknown (kèm lý do của giao dịch đó); còn lại NotPaid
        var decisive = results.FirstOrDefault(x => x.Result.Outcome == PaymentReconcileOutcome.Paid);

        if (decisive.Result == null)
            decisive = results.FirstOrDefault(x => x.Result.Outcome == PaymentReconcileOutcome.Unknown);

        if (decisive.Result == null)
            decisive = results[^1];

        return decisive.Result with { Reason = $"txn {decisive.TxnRef}: {decisive.Result.Reason}" };
    }

    private static PaymentReconcileResult NotPaid(string reason) => new(PaymentReconcileOutcome.NotPaid, reason);

    private static PaymentReconcileResult Unknown(string reason) => new(PaymentReconcileOutcome.Unknown, reason);

    // Ngưỡng lọc thô theo link ngắn nhất trong các provider; lọc chính xác theo provider ở bước đối soát
    public async Task<List<int>> GetAfterSalePaymentIdsDueForReconcileAsync(DateTime utcNow) =>
        await _paymentRepository.GetAfterSalePaymentIdsDueForReconcileAsync(
            utcNow,
            utcNow.AddMinutes(-Math.Max(1, _providers.All.Select(x => x.LinkLifetimeMinutes).DefaultIfEmpty(1).Min())),
            200);

    public async Task<PaymentReconcileResult> ReconcileAfterSalePaymentAsync(
        int paymentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetByIdAsync(paymentId);

        if (payment?.AfterSaleId == null)
            throw new NotFoundException("Không tìm thấy khoản thu after-sale.");

        if (payment.PaymentStatus == PaymentStatus.Paid)
            return new PaymentReconcileResult(PaymentReconcileOutcome.Paid, "already paid");

        var provider = await ProviderForAsync(payment);

        if (provider == null || !provider.IsConfigured)
            return await RecordAfterSaleUnresolvedAsync(paymentId, "payment provider not configured", utcNow);

        // Chỉ giao dịch có link đã hết hạn: link còn mở thì khách có thể đang thanh toán
        var pending = (await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(paymentId))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending &&
                        x.CreatedAt.AddMinutes(provider.LinkLifetimeMinutes) <= utcNow)
            .OrderBy(x => x.Id)
            .ToList();

        if (pending.Count == 0)
            return NotPaid($"no expired pending {provider.Code} transaction");

        PaymentReconcileResult? unknown = null;

        foreach (var transaction in pending)
        {
            var result = await ReconcileTransactionAsync(provider, transaction, null, utcNow, cancellationToken);

            if (result.Outcome == PaymentReconcileOutcome.Paid)
            {
                _logger.LogInformation(
                    "{Provider}: khoản thu after-sale {PaymentId} đã thanh toán (giao dịch {TxnRef}), ghi nhận thay callback.",
                    provider.Code,
                    paymentId,
                    transaction.Id);
                return result with { Reason = $"txn {transaction.Id}: {result.Reason}" };
            }

            if (result.Outcome == PaymentReconcileOutcome.Unknown)
            {
                unknown ??= result with { Reason = $"txn {transaction.Id}: {result.Reason}" };
                continue;
            }

            // Cổng xác nhận chưa thanh toán: đóng giao dịch (khách mở link mới được), khoản thu vẫn Pending
            if (!await MarkTransactionFailedAsync(transaction.Id))
                unknown ??= Unknown($"txn {transaction.Id}: concurrent update");
        }

        if (unknown != null)
            return await RecordAfterSaleUnresolvedAsync(paymentId, unknown.Reason, utcNow);

        return NotPaid($"not paid at {provider.Code}");
    }

    // Giao dịch Pending → Failed; false = vừa bị callback/đối soát khác ghi (concurrency token)
    private async Task<bool> MarkTransactionFailedAsync(int transactionId)
    {
        _unitOfWork.ClearChangeTracker();

        var transaction = await _paymentTransactionRepository.GetByIdAsync(transactionId);

        if (transaction == null || transaction.PaymentStatus != PaymentStatus.Pending)
            return transaction?.PaymentStatus == PaymentStatus.Failed;

        transaction.PaymentStatus = PaymentStatus.Failed;

        try
        {
            await _unitOfWork.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            _unitOfWork.ClearChangeTracker();
            return false;
        }
    }

    private async Task<PaymentReconcileResult> RecordAfterSaleUnresolvedAsync(int paymentId, string reason, DateTime utcNow)
    {
        _unitOfWork.ClearChangeTracker();

        var payment = await _paymentRepository.GetByIdAsync(paymentId);

        // Callback/đối soát khác vừa ghi nhận thanh toán trong lúc hỏi cổng
        if (payment?.PaymentStatus == PaymentStatus.Paid)
            return new PaymentReconcileResult(PaymentReconcileOutcome.Paid, "paid (recorded concurrently)");

        // Khoản đã miễn vẫn được hỏi tiếp (link cũ có thể đã thu tiền)
        if (payment == null || payment.PaymentStatus is not (PaymentStatus.Pending or PaymentStatus.Cancelled))
            return Unknown(reason);

        var needsReview = UnpaidOrderExpiryRules.RecordUnresolved(payment, reason, utcNow, _reconcileOptions);

        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _unitOfWork.ClearChangeTracker();
            return Unknown(reason);
        }

        if (needsReview)
        {
            _logger.LogError(
                "Khoản thu after-sale {PaymentId}: cổng chưa xác định sau {Attempts} lần ({Reason}); cần admin kiểm tra.",
                paymentId,
                payment.ReconcileAttempts,
                payment.LastReconcileResult);
        }
        else
        {
            _logger.LogWarning(
                "Khoản thu after-sale {PaymentId}: chưa xác định được thanh toán ({Reason}), thử lại lúc {NextAt:o}.",
                paymentId,
                payment.LastReconcileResult,
                payment.NextReconcileAt);
        }

        return Unknown(reason);
    }

    private async Task<PaymentReconcileResult> ReconcileTransactionAsync(
        IPaymentProvider provider,
        PaymentTransaction transaction,
        DateTime? paymentExpiresAt,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        // Link hết hạn theo thời gian sống của cổng, không vượt hạn thanh toán của đơn
        var linkExpiresAt = transaction.CreatedAt.AddMinutes(provider.LinkLifetimeMinutes);
        if (paymentExpiresAt.HasValue && paymentExpiresAt.Value < linkExpiresAt)
            linkExpiresAt = paymentExpiresAt.Value;

        var status = await provider.QueryPaymentAsync(transaction, linkExpiresAt, utcNow, cancellationToken);

        if (status.State == ProviderPaymentState.NotPaid)
            return NotPaid(status.Reason);

        if (status.State == ProviderPaymentState.Unknown)
            return Unknown(status.Reason);

        if (status.Amount != transaction.Amount)
        {
            _logger.LogError(
                "{Provider}: giao dịch {TxnRef} thành công nhưng số tiền không khớp, cần kiểm tra thủ công.",
                provider.Code,
                transaction.Id);
            return Unknown("success with a different amount");
        }

        try
        {
            await ApplyProviderResultAsync(transaction, isSuccess: true, status.ProviderTransactionNo, provider.Code);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Callback vừa ghi cùng giao dịch: lượt sau đọc trạng thái mới
            _logger.LogWarning("{Provider}: giao dịch {TxnRef} xung đột cập nhật khi đối soát, hoãn.", provider.Code, transaction.Id);
            return Unknown("concurrent update");
        }

        _logger.LogInformation(
            "{Provider}: giao dịch {TxnRef} đã thanh toán tại cổng ({TransactionNo}), ghi nhận thay callback.",
            provider.Code,
            transaction.Id,
            status.ProviderTransactionNo);

        // Giao dịch mang số tiền cũ (superseded) chỉ sinh nghĩa vụ hoàn, payment vẫn chưa thanh toán
        var payment = await _paymentRepository.GetByIdAsync(transaction.PaymentId);

        // Tiền về khi khoản after-sale không còn nhận tiền: giao dịch đã thu (đừng đóng thành Failed), đã có nghĩa vụ hoàn
        if (payment is { AfterSaleId: not null, PaymentStatus: PaymentStatus.Cancelled })
            return new PaymentReconcileResult(PaymentReconcileOutcome.Paid, "paid after the charge was closed (refund obligation)");

        return payment?.PaymentStatus == PaymentStatus.Paid
            ? new PaymentReconcileResult(PaymentReconcileOutcome.Paid, status.Reason)
            : NotPaid("paid with a superseded amount (refund obligation)");
    }

    private async Task<string> OrderCurrencyAsync(int orderId) =>
        (await _orderRepository.GetByIdAsync(orderId))?.Currency ?? "VND";

    public async Task<List<PaymentReconciliationItemDto>> GetReconciliationQueueAsync(
        bool reviewOnly,
        CancellationToken cancellationToken = default)
    {
        var payments = await _paymentRepository.GetUnresolvedOnlinePaymentsAsync(
            DateTime.UtcNow, reviewOnly, cancellationToken);

        payments.AddRange(await _paymentRepository.GetUnresolvedAfterSalePaymentsAsync(reviewOnly, cancellationToken));

        var result = new List<PaymentReconciliationItemDto>();

        foreach (var payment in payments)
        {
            var transactions = await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id);

            result.Add(new PaymentReconciliationItemDto
            {
                OrderId = payment.OrderId,
                PaymentId = payment.Id,
                AfterSaleId = payment.AfterSaleId,
                Purpose = payment.Purpose,
                ProviderCode = (await ProviderForAsync(payment))?.Code,
                Amount = payment.Amount,
                PaymentExpiresAt = payment.AfterSaleId == null ? payment.Orders?.PaymentExpiresAt : null,
                ReconcileAttempts = payment.ReconcileAttempts,
                LastReconcileResult = payment.LastReconcileResult,
                NextReconcileAt = payment.NextReconcileAt,
                ReconcileReviewRequiredAt = payment.ReconcileReviewRequiredAt,
                PendingTransactionIds = transactions
                    .Where(x => x.PaymentStatus == PaymentStatus.Pending)
                    .Select(x => x.Id)
                    .OrderBy(x => x)
                    .ToList()
            });
        }

        return result;
    }

    // =========================================================
    // RETURN (browser redirect)
    // =========================================================

    public async Task<PaymentReturnStatus> GetReturnStatusAsync(
        string providerCode,
        IEnumerable<KeyValuePair<string, string>> parameters)
    {
        var provider = _providers.Find(providerCode);
        var callback = provider?.ParseCallback(parameters.ToList());

        var result = new PaymentReturnStatus
        {
            IsSignatureValid = callback?.IsAuthentic == true,
            ProviderResponseCode = callback?.IsAuthentic == true ? callback.ResponseCode : null
        };

        if (provider == null || callback is not { IsAuthentic: true, TransactionId: { } transactionId })
            return result;

        var transaction = await _paymentTransactionRepository.GetByIdAsync(transactionId);

        if (transaction == null)
            return result;

        var payment = await PaymentForProviderAsync(transaction, provider.Code);

        result.OrderId = payment?.OrderId;
        result.AfterSaleId = payment?.AfterSaleId;
        result.PaymentStatus = payment?.PaymentStatus;

        return result;
    }
}
