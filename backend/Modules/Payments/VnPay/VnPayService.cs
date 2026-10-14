using System.Globalization;
using Microsoft.EntityFrameworkCore;
using es;
using Microsoft.Extensions.Options;

public class VnPayIpnResult
{
    public string RspCode { get; set; } = null!;

    public string Message { get; set; } = null!;
}

public class VnPayReturnResultDto
{
    public bool IsSignatureValid { get; set; }

    public int? OrderId { get; set; }

    // Trạng thái theo DB (chỉ IPN có chữ ký mới cập nhật được)
    public PaymentStatus? PaymentStatus { get; set; }

    public string? VnPayResponseCode { get; set; }
}

// Kết quả đối soát QueryDR trước khi hủy đơn quá hạn
public enum VnPayReconcileOutcome
{
    // Không giao dịch nào đã thanh toán (thất bại, không tìm thấy, link hết hạn chưa hoàn tất, không có giao dịch Pending)
    NotPaid,

    // Có giao dịch thành công: đã ghi nhận như IPN hợp lệ → không hủy
    Paid,

    // Timeout/lỗi mạng/sai chữ ký/mã chưa rõ → bỏ qua lượt này, thử lại lượt sau
    Unknown
}

// Reason: lý do ngắn (không chứa secret/chữ ký) để ghi lên payment và cho admin xem
public sealed record VnPayReconcileResult(VnPayReconcileOutcome Outcome, string Reason);

// Đơn VNPay quá hạn còn chờ đối soát (admin theo dõi / xử lý thủ công)
public class VnPayReconciliationItemDto
{
    public int OrderId { get; set; }
    public int PaymentId { get; set; }
    // Khoản thu after-sale (null = payment của đơn)
    public int? AfterSaleId { get; set; }
    public PaymentPurpose Purpose { get; set; }
    public decimal Amount { get; set; }
    public DateTime? PaymentExpiresAt { get; set; }
    public int ReconcileAttempts { get; set; }
    public string? LastReconcileResult { get; set; }
    public DateTime? NextReconcileAt { get; set; }
    public DateTime? ReconcileReviewRequiredAt { get; set; }
    public List<int> PendingTransactionIds { get; set; } = [];
}

public interface IVnPayService
{
    // Tạo URL thanh toán cho payment Pending của order (mỗi lần tạo = 1 PaymentTransaction)
    Task<string> CreatePaymentUrlAsync(int orderId, string clientIp);

    // URL thanh toán khoản thu thêm của after-sale (chênh lệch đổi hàng / phí ship nhận lại hàng)
    Task<string> CreateAfterSalePaymentUrlAsync(int afterSaleId, string clientIp);

    // IPN server-to-server của VNPay: nguồn duy nhất xác nhận thanh toán
    Task<VnPayIpnResult> HandleIpnAsync(IEnumerable<KeyValuePair<string, string>> query);

    // Redirect của trình duyệt: chỉ đọc trạng thái trong DB, không xác nhận thanh toán
    Task<VnPayReturnResultDto> GetReturnStatusAsync(IEnumerable<KeyValuePair<string, string>> query);

    // QueryDR các giao dịch Pending của đơn trước khi hủy vì quá hạn thanh toán (policy 19)
    Task<VnPayReconcileResult> ReconcileBeforeExpiryAsync(
        int orderId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    // Đơn VNPay đã quá hạn thanh toán nhưng chưa hủy được vì QueryDR chưa chắc chắn
    Task<List<VnPayReconciliationItemDto>> GetReconciliationQueueAsync(
        bool reviewOnly,
        CancellationToken cancellationToken = default);

    // QueryDR các giao dịch Pending có link đã hết hạn của 1 khoản thu after-sale:
    // Paid → ghi nhận như IPN; NotPaid → giao dịch Failed (khách trả lại được); Unknown → backoff + review.
    Task<VnPayReconcileResult> ReconcileAfterSalePaymentAsync(
        int paymentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<List<int>> GetAfterSalePaymentIdsDueForReconcileAsync(DateTime utcNow);
}

public class VnPayService : IVnPayService
{
    private const string PaymentCode = "VNPAY";

    private readonly VnPayOptions _options;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IPaymentTransactionRepository _paymentTransactionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<VnPayService> _logger;
    private readonly IPaymentRefundService _paymentRefundService;
    private readonly IVnPayQueryClient _queryClient;
    private readonly UnpaidOrderOptions _reconcileOptions;

    public VnPayService(
        IOptions<VnPayOptions> options,
        IPaymentRepository paymentRepository,
        IPaymentMethodRepository paymentMethodRepository,
        IPaymentTransactionRepository paymentTransactionRepository,
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        ILogger<VnPayService> logger,
        IPaymentRefundService paymentRefundService,
        IVnPayQueryClient queryClient,
        IOptions<UnpaidOrderOptions> reconcileOptions)
    {
        _reconcileOptions = reconcileOptions.Value;
        _paymentRefundService = paymentRefundService;
        _queryClient = queryClient;
        _options = options.Value;
        _paymentRepository = paymentRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _paymentTransactionRepository = paymentTransactionRepository;
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _logger = logger;
    }

    // =========================================================
    // CREATE PAYMENT URL
    // =========================================================

    public async Task<string> CreatePaymentUrlAsync(int orderId, string clientIp)
    {
        if (!_options.IsConfigured)
        {
            throw new BadRequestException("Cổng thanh toán VNPay chưa được cấu hình.");
        }

        var payment =
            await _paymentRepository.GetPaymentByOrderId(orderId)
            ?? throw new NotFoundException("Không tìm thấy thông tin thanh toán của đơn hàng.");

        var paymentMethod =
            await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId)
            ?? throw new NotFoundException("Không tìm thấy phương thức thanh toán.");

        if (paymentMethod.PaymentCode != PaymentCode)
        {
            throw new BadRequestException("Đơn hàng không thanh toán qua VNPay.");
        }

        if (payment.PaymentStatus == PaymentStatus.Paid)
        {
            throw new BadRequestException("Đơn hàng đã được thanh toán.");
        }

        var order =
            await _orderRepository.GetByIdAsync(orderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != _currentUserService.UserId)
        {
            throw new ForbiddenException("Đơn hàng không thuộc về bạn.");
        }

        if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled)
        {
            throw new BadRequestException("Đơn hàng đã bị hủy.");
        }

        // Làm tròn giây: CreatedAt của giao dịch tái tạo đúng vnp_CreateDate (QueryDR gửi lại làm vnp_TransactionDate)
        var utcNow = DateTime.UtcNow;
        utcNow = utcNow.AddTicks(-(utcNow.Ticks % TimeSpan.TicksPerSecond));

        // Hạn thanh toán chốt lúc đặt (policy 8): quá hạn thì không cấp link mới
        if (order.PaymentExpiresAt.HasValue && utcNow >= order.PaymentExpiresAt.Value)
        {
            throw new BadRequestException("Đơn hàng đã quá hạn thanh toán.");
        }

        // VNPay nhận số tiền VND nguyên (x100)
        if (payment.Amount <= 0 || payment.Amount != decimal.Truncate(payment.Amount))
        {
            throw new BadRequestException("Số tiền thanh toán không hợp lệ cho VNPay (phải là VND nguyên).");
        }

        var transaction = new PaymentTransaction
        {
            PaymentId = payment.Id,
            PaymentStatus = PaymentStatus.Pending,
            Amount = payment.Amount,
            CreatedAt = utcNow
        };

        await _paymentTransactionRepository.AddAsync(transaction);
        await _unitOfWork.SaveChangesAsync();

        // Link không sống lâu hơn hạn thanh toán của đơn
        var expireUtc = utcNow.AddMinutes(_options.ExpireMinutes);
        if (order.PaymentExpiresAt.HasValue && order.PaymentExpiresAt.Value < expireUtc)
            expireUtc = order.PaymentExpiresAt.Value;

        return BuildPaymentUrl(payment, transaction, $"Thanh toan don hang {orderId}", clientIp, utcNow, expireUtc);
    }

    public async Task<string> CreateAfterSalePaymentUrlAsync(int afterSaleId, string clientIp)
    {
        if (!_options.IsConfigured)
            throw new BadRequestException("Cổng thanh toán VNPay chưa được cấu hình.");

        var payments = await _paymentRepository.GetAfterSalePaymentsAsync(afterSaleId);
        var due = payments.FirstOrDefault(x => x.PaymentStatus == PaymentStatus.Pending)
            ?? throw new BadRequestException("Yêu cầu after-sale không có khoản cần thanh toán.");

        var order = await _orderRepository.GetByIdAsync(due.OrderId)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");

        if (order.UserID != _currentUserService.UserId)
            throw new ForbiddenException("Yêu cầu after-sale không thuộc về bạn.");

        if (due.Amount <= 0 || due.Amount != decimal.Truncate(due.Amount))
            throw new BadRequestException("Số tiền thanh toán không hợp lệ cho VNPay (phải là VND nguyên).");

        var utcNow = DateTime.UtcNow;
        utcNow = utcNow.AddTicks(-(utcNow.Ticks % TimeSpan.TicksPerSecond));

        // Không mở giao dịch mới khi giao dịch trước chưa có kết quả: link còn hiệu lực → dùng link đó;
        // link hết hạn → QueryDR trước (đã trả → không thu lại; chưa rõ → chờ đối soát)
        var pending = (await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(due.Id))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending)
            .ToList();

        if (pending.Any(x => x.CreatedAt.AddMinutes(_options.ExpireMinutes) > utcNow))
            throw new BadRequestException("Đang có link thanh toán còn hiệu lực cho khoản này, vui lòng dùng link đó hoặc chờ hết hạn.");

        if (pending.Count > 0)
        {
            var result = await ReconcileAfterSalePaymentAsync(due.Id, utcNow);

            if (result.Outcome == VnPayReconcileOutcome.Paid)
                throw new BadRequestException("Khoản này đã được thanh toán.");

            if (result.Outcome == VnPayReconcileOutcome.Unknown)
                throw new BadRequestException("Chưa xác minh được giao dịch trước với VNPay, vui lòng thử lại sau.");

            _unitOfWork.ClearChangeTracker();
        }

        var payment = await _paymentRepository.GetByIdAsync(due.Id)
            ?? throw new NotFoundException("Không tìm thấy khoản thanh toán.");

        if (payment.PaymentStatus != PaymentStatus.Pending)
            throw new BadRequestException("Khoản này đã được thanh toán.");

        var transaction = new PaymentTransaction
        {
            PaymentId = payment.Id,
            PaymentStatus = PaymentStatus.Pending,
            Amount = payment.Amount,
            CreatedAt = utcNow
        };

        await _paymentTransactionRepository.AddAsync(transaction);
        await _unitOfWork.SaveChangesAsync();

        return BuildPaymentUrl(
            payment,
            transaction,
            $"Thanh toan after-sale {afterSaleId}",
            clientIp,
            utcNow,
            utcNow.AddMinutes(_options.ExpireMinutes));
    }

    private string BuildPaymentUrl(
        Payment payment,
        PaymentTransaction transaction,
        string orderInfo,
        string clientIp,
        DateTime utcNow,
        DateTime expireUtc)
    {
        // VNPay dùng giờ Việt Nam (GMT+7)
        var parameters = new Dictionary<string, string>
        {
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_Amount"] = ((long)(payment.Amount * 100)).ToString(CultureInfo.InvariantCulture),
            ["vnp_CurrCode"] = "VND",
            ["vnp_TxnRef"] = transaction.Id.ToString(CultureInfo.InvariantCulture),
            ["vnp_OrderInfo"] = orderInfo,
            ["vnp_OrderType"] = "other",
            ["vnp_Locale"] = "vn",
            ["vnp_ReturnUrl"] = _options.ReturnUrl,
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(clientIp) ? "127.0.0.1" : clientIp,
            ["vnp_CreateDate"] = VnPayQueryClient.FormatVnTime(utcNow),
            ["vnp_ExpireDate"] = VnPayQueryClient.FormatVnTime(expireUtc)
        };

        var query = VnPaySignature.BuildQuery(parameters);
        var secureHash = VnPaySignature.Sign(query, _options.HashSecret);

        return $"{_options.BaseUrl}?{query}&{VnPaySignature.SecureHashKey}={secureHash}";
    }

    // =========================================================
    // IPN
    // =========================================================
    //
    // Mã trả về theo đặc tả VNPay: 00 thành công, 01 không tìm thấy giao dịch,
    // 02 đã xác nhận trước đó, 04 sai số tiền, 97 sai chữ ký, 99 lỗi khác.

    public async Task<VnPayIpnResult> HandleIpnAsync(
        IEnumerable<KeyValuePair<string, string>> query)
    {
        try
        {
            return await HandleIpnCoreAsync(query);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Payment/giao dịch vừa bị tiến trình khác đổi (job hủy đơn quá hạn, IPN lặp đồng thời):
            // không ghi gì; trả 99 để VNPay gửi lại, lần sau xử lý trên trạng thái mới (đơn đã hủy →
            // ghi nghĩa vụ hoàn tiền)
            _logger.LogWarning("VNPay IPN: xung đột cập nhật payment, yêu cầu VNPay gửi lại.");
            return Result("99", "Unknown error");
        }
    }

    private async Task<VnPayIpnResult> HandleIpnCoreAsync(
        IEnumerable<KeyValuePair<string, string>> query)
    {
        if (!_options.IsConfigured)
            return Result("99", "Merchant not configured");

        var parameters = query.ToList();

        if (!VnPaySignature.Verify(parameters, _options.HashSecret))
            return Result("97", "Invalid signature");

        var values = parameters.ToDictionary(x => x.Key, x => x.Value);

        if (!int.TryParse(values.GetValueOrDefault("vnp_TxnRef"), out var transactionId))
            return Result("01", "Order not found");

        var transaction =
            await _paymentTransactionRepository.GetByIdAsync(transactionId);

        if (transaction == null)
            return Result("01", "Order not found");

        if (!long.TryParse(values.GetValueOrDefault("vnp_Amount"), out var amount) ||
            amount != (long)(transaction.Amount * 100))
        {
            return Result("04", "invalid amount");
        }

        var isSuccess =
            values.GetValueOrDefault("vnp_ResponseCode") == "00" &&
            values.GetValueOrDefault("vnp_TransactionStatus") == "00";

        return await ApplyProviderResultAsync(
            transaction,
            isSuccess,
            values.GetValueOrDefault("vnp_TransactionNo"));
    }

    // Ghi kết quả VNPay đã xác thực (IPN có chữ ký hoặc QueryDR có chữ ký) lên giao dịch/payment/order.
    // Dùng chung để QueryDR theo đúng luật idempotency và nghĩa vụ hoàn tiền của IPN.
    private async Task<VnPayIpnResult> ApplyProviderResultAsync(
        PaymentTransaction transaction,
        bool isSuccess,
        string? providerTransactionNo)
    {
        var transactionId = transaction.Id;

        // Đã xử lý: Paid, hoặc Failed mà lần này cũng báo lỗi (IPN gửi lại)
        if (transaction.PaymentStatus == PaymentStatus.Paid ||
            (transaction.PaymentStatus != PaymentStatus.Pending && !isSuccess))
        {
            return Result("02", "Order already confirmed");
        }

        // Còn lại: Pending, hoặc Failed (đã bị vô hiệu / báo lỗi trước) nhưng giờ báo thành công:
        // VNPay đã thu tiền nên phải ghi nhận, không được bỏ qua

        var payment =
            await _paymentRepository.GetByIdAsync(transaction.PaymentId);

        if (payment == null)
            return Result("01", "Order not found");

        transaction.ProviderTransactionId = providerTransactionNo;

        if (!isSuccess)
        {
            // Giao dịch lỗi/hủy: payment vẫn Pending để khách thanh toán lại
            transaction.PaymentStatus = PaymentStatus.Failed;

            await _unitOfWork.SaveChangesAsync();

            return Result("00", "Confirm Success");
        }

        // URL cũ mang số tiền khác tổng hiện tại (đơn đã đổi địa chỉ/tổng tiền): ghi nhận tiền
        // đã thu để hoàn, không đánh dấu order đã thanh toán với số tiền sai
        if (transaction.Amount != payment.Amount)
        {
            transaction.PaymentStatus = PaymentStatus.Paid;

            _logger.LogWarning(
                "VNPay: giao dịch {TxnRef} ({TransactionNo}) thanh toán {Paid} nhưng payment {PaymentId} hiện là {Expected}; cần hoàn tiền.",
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
                $"vnpay:superseded:txn:{transaction.Id}");

            await _unitOfWork.SaveChangesAsync();

            return Result("00", "Confirm Success");
        }

        if (payment.PaymentStatus == PaymentStatus.Paid)
        {
            // Đã có giao dịch khác thanh toán thành công: tiền lần này cần hoàn
            transaction.PaymentStatus = PaymentStatus.Paid;

            _logger.LogWarning(
                "VNPay: payment {PaymentId} đã Paid nhưng nhận thêm giao dịch thành công {TxnRef} ({TransactionNo}); cần hoàn tiền.",
                payment.Id,
                transactionId,
                providerTransactionNo);

            await _paymentRefundService.AddObligationAsync(
                payment,
                transaction,
                transaction.Amount,
                await OrderCurrencyAsync(payment.OrderId),
                PaymentRefundReason.DuplicatePayment,
                $"vnpay:duplicate:txn:{transaction.Id}");

            await _unitOfWork.SaveChangesAsync();

            return Result("02", "Order already confirmed");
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
                    "VNPay: order {OrderId} đã hủy nhưng thanh toán thành công ({TransactionNo}); cần hoàn tiền.",
                    order.Id,
                    providerTransactionNo);

                await _paymentRefundService.AddObligationAsync(
                    payment,
                    transaction,
                    transaction.Amount,
                    order.Currency,
                    PaymentRefundReason.PaymentAfterCancellation,
                    $"vnpay:after-cancel:txn:{transaction.Id}");
            }
        }

        await _unitOfWork.SaveChangesAsync();

        return Result("00", "Confirm Success");
    }

    // =========================================================
    // QUERYDR (đối soát trước khi hủy đơn quá hạn)
    // =========================================================
    //
    // IPN có thể tới trễ: trước khi hủy đơn quá hạn, hỏi VNPay từng giao dịch Pending.
    // vnp_ResponseCode 00 + vnp_TransactionStatus 00 (đúng số tiền, loại 01 = thanh toán) → ghi nhận như IPN;
    // 91 (không tìm thấy), trạng thái 02 (lỗi) / 04 (đảo) / 01 (chưa hoàn tất mà link đã hết hạn) → chưa thanh toán;
    // còn lại (timeout, sai chữ ký, mã khác, xung đột ghi) → Unknown, không hủy lượt này.
    // Không chạy trong DB transaction của caller (gọi HTTP).

    public async Task<VnPayReconcileResult> ReconcileBeforeExpiryAsync(
        int orderId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetPaymentByOrderId(orderId);

        if (payment == null)
            return NotPaid("no payment");

        var paymentMethod = await _paymentMethodRepository.GetByIdAsync(payment.PaymentMethodId);

        if (paymentMethod?.PaymentCode != PaymentCode)
            return NotPaid("not a VNPay payment");

        var pending = (await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending)
            .OrderBy(x => x.Id)
            .ToList();

        if (pending.Count == 0)
            return NotPaid("no pending VNPay transaction");

        if (!_options.IsConfigured)
        {
            // Có link VNPay đang Pending nhưng không hỏi được → không hủy mù
            _logger.LogWarning("VNPay chưa cấu hình: không đối soát được đơn {OrderId}, hoãn hủy.", orderId);
            return Unknown("VNPay not configured");
        }

        var paymentExpiresAt = (await _orderRepository.GetByIdAsync(orderId))?.PaymentExpiresAt;

        var results = new List<(int TxnRef, VnPayReconcileResult Result)>();

        foreach (var transaction in pending)
        {
            results.Add((transaction.Id,
                await ReconcileTransactionAsync(transaction, paymentExpiresAt, utcNow, cancellationToken)));
        }

        // Paid thắng; còn giao dịch chưa rõ thì Unknown (kèm lý do của giao dịch đó); còn lại NotPaid
        var decisive = results.FirstOrDefault(x => x.Result.Outcome == VnPayReconcileOutcome.Paid);

        if (decisive.Result == null)
            decisive = results.FirstOrDefault(x => x.Result.Outcome == VnPayReconcileOutcome.Unknown);

        if (decisive.Result == null)
            decisive = results[^1];

        return decisive.Result with { Reason = $"txn {decisive.TxnRef}: {decisive.Result.Reason}" };
    }

    private static VnPayReconcileResult NotPaid(string reason) => new(VnPayReconcileOutcome.NotPaid, reason);

    private static VnPayReconcileResult Unknown(string reason) => new(VnPayReconcileOutcome.Unknown, reason);

    public async Task<List<int>> GetAfterSalePaymentIdsDueForReconcileAsync(DateTime utcNow) =>
        await _paymentRepository.GetAfterSalePaymentIdsDueForReconcileAsync(
            utcNow,
            utcNow.AddMinutes(-Math.Max(1, _options.ExpireMinutes)),
            200);

    public async Task<VnPayReconcileResult> ReconcileAfterSalePaymentAsync(
        int paymentId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetByIdAsync(paymentId);

        if (payment?.AfterSaleId == null)
            throw new NotFoundException("Không tìm thấy khoản thu after-sale.");

        if (payment.PaymentStatus == PaymentStatus.Paid)
            return new VnPayReconcileResult(VnPayReconcileOutcome.Paid, "already paid");

        if (!_options.IsConfigured)
            return await RecordAfterSaleUnresolvedAsync(paymentId, "VNPay not configured", utcNow);

        // Chỉ giao dịch có link đã hết hạn: link còn mở thì khách có thể đang thanh toán
        var pending = (await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(paymentId))
            .Where(x => x.PaymentStatus == PaymentStatus.Pending &&
                        x.CreatedAt.AddMinutes(_options.ExpireMinutes) <= utcNow)
            .OrderBy(x => x.Id)
            .ToList();

        if (pending.Count == 0)
            return NotPaid("no expired pending VNPay transaction");

        VnPayReconcileResult? unknown = null;

        foreach (var transaction in pending)
        {
            var result = await ReconcileTransactionAsync(transaction, null, utcNow, cancellationToken);

            if (result.Outcome == VnPayReconcileOutcome.Paid)
            {
                _logger.LogInformation(
                    "VNPay QueryDR: khoản thu after-sale {PaymentId} đã thanh toán (giao dịch {TxnRef}), ghi nhận thay IPN.",
                    paymentId,
                    transaction.Id);
                return result with { Reason = $"txn {transaction.Id}: {result.Reason}" };
            }

            if (result.Outcome == VnPayReconcileOutcome.Unknown)
            {
                unknown ??= result with { Reason = $"txn {transaction.Id}: {result.Reason}" };
                continue;
            }

            // VNPay xác nhận chưa thanh toán: đóng giao dịch (khách mở link mới được), khoản thu vẫn Pending
            if (!await MarkTransactionFailedAsync(transaction.Id))
                unknown ??= Unknown($"txn {transaction.Id}: concurrent update");
        }

        if (unknown != null)
            return await RecordAfterSaleUnresolvedAsync(paymentId, unknown.Reason, utcNow);

        return NotPaid("not paid at VNPay");
    }

    // Giao dịch Pending → Failed; false = vừa bị IPN/đối soát khác ghi (concurrency token)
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

    private async Task<VnPayReconcileResult> RecordAfterSaleUnresolvedAsync(int paymentId, string reason, DateTime utcNow)
    {
        _unitOfWork.ClearChangeTracker();

        var payment = await _paymentRepository.GetByIdAsync(paymentId);

        // IPN/đối soát khác vừa ghi nhận thanh toán trong lúc hỏi VNPay
        if (payment?.PaymentStatus == PaymentStatus.Paid)
            return new VnPayReconcileResult(VnPayReconcileOutcome.Paid, "paid (recorded concurrently)");

        if (payment == null || payment.PaymentStatus != PaymentStatus.Pending)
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
                "Khoản thu after-sale {PaymentId}: VNPay chưa xác định sau {Attempts} lần ({Reason}); cần admin kiểm tra.",
                paymentId,
                payment.ReconcileAttempts,
                payment.LastReconcileResult);
        }
        else
        {
            _logger.LogWarning(
                "Khoản thu after-sale {PaymentId}: chưa xác định được thanh toán VNPay ({Reason}), thử lại lúc {NextAt:o}.",
                paymentId,
                payment.LastReconcileResult,
                payment.NextReconcileAt);
        }

        return Unknown(reason);
    }

    private async Task<VnPayReconcileResult> ReconcileTransactionAsync(
        PaymentTransaction transaction,
        DateTime? paymentExpiresAt,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var response = await _queryClient.QueryAsync(transaction, cancellationToken);

        if (!response.IsTrusted)
            return Unknown(response.FailureReason ?? "untrusted response");

        if (response.ResponseCode == "91")
            return NotPaid("vnp_ResponseCode 91 (not found)");

        if (response.ResponseCode != "00")
        {
            _logger.LogWarning(
                "VNPay QueryDR giao dịch {TxnRef}: vnp_ResponseCode {ResponseCode}, hoãn hủy.",
                transaction.Id,
                response.ResponseCode);
            return Unknown($"vnp_ResponseCode {response.ResponseCode}");
        }

        switch (response.TransactionStatus)
        {
            case "00":
                break;

            case "02":
            case "04":
                return NotPaid($"vnp_TransactionStatus {response.TransactionStatus}");

            case "01":
                // Chưa hoàn tất: chỉ coi là bỏ dở khi link thanh toán đã hết hạn
                var linkExpiresAt = transaction.CreatedAt.AddMinutes(_options.ExpireMinutes);
                if (paymentExpiresAt.HasValue && paymentExpiresAt.Value < linkExpiresAt)
                    linkExpiresAt = paymentExpiresAt.Value;

                return utcNow >= linkExpiresAt
                    ? NotPaid("vnp_TransactionStatus 01, payment link expired")
                    : Unknown("vnp_TransactionStatus 01, payment link still open");

            default:
                // 05/06/09 (hoàn tiền), 07 (nghi gian lận), mã lạ: cần người xem
                _logger.LogWarning(
                    "VNPay QueryDR giao dịch {TxnRef}: vnp_TransactionStatus {Status}, hoãn hủy.",
                    transaction.Id,
                    response.TransactionStatus);
                return Unknown($"vnp_TransactionStatus {response.TransactionStatus}");
        }

        if (response.TransactionType.Length > 0 && response.TransactionType != "01")
        {
            _logger.LogWarning(
                "VNPay QueryDR giao dịch {TxnRef}: vnp_TransactionType {Type} không phải thanh toán, hoãn hủy.",
                transaction.Id,
                response.TransactionType);
            return Unknown($"vnp_TransactionType {response.TransactionType}");
        }

        if (!long.TryParse(response.Amount, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ||
            amount != (long)(transaction.Amount * 100))
        {
            _logger.LogError(
                "VNPay QueryDR giao dịch {TxnRef}: thành công nhưng số tiền không khớp, cần kiểm tra thủ công.",
                transaction.Id);
            return Unknown("success with a different amount");
        }

        try
        {
            await ApplyProviderResultAsync(
                transaction,
                isSuccess: true,
                response.TransactionNo.Length > 0 ? response.TransactionNo : null);
        }
        catch (DbUpdateConcurrencyException)
        {
            // IPN vừa ghi cùng giao dịch: lượt sau đọc trạng thái mới
            _logger.LogWarning("VNPay QueryDR giao dịch {TxnRef}: xung đột cập nhật, hoãn.", transaction.Id);
            return Unknown("concurrent update");
        }

        _logger.LogInformation(
            "VNPay QueryDR: giao dịch {TxnRef} đã thanh toán tại VNPay ({TransactionNo}), ghi nhận thay IPN.",
            transaction.Id,
            response.TransactionNo);

        // Giao dịch mang số tiền cũ (superseded) chỉ sinh nghĩa vụ hoàn, payment vẫn chưa thanh toán
        var payment = await _paymentRepository.GetByIdAsync(transaction.PaymentId);

        return payment?.PaymentStatus == PaymentStatus.Paid
            ? new VnPayReconcileResult(VnPayReconcileOutcome.Paid, "paid at VNPay")
            : NotPaid("paid with a superseded amount (refund obligation)");
    }

    private async Task<string> OrderCurrencyAsync(int orderId) =>
        (await _orderRepository.GetByIdAsync(orderId))?.Currency ?? "VND";

    public async Task<List<VnPayReconciliationItemDto>> GetReconciliationQueueAsync(
        bool reviewOnly,
        CancellationToken cancellationToken = default)
    {
        var payments = await _paymentRepository.GetUnresolvedOnlinePaymentsAsync(
            DateTime.UtcNow, reviewOnly, cancellationToken);

        payments.AddRange(await _paymentRepository.GetUnresolvedAfterSalePaymentsAsync(reviewOnly, cancellationToken));

        var result = new List<VnPayReconciliationItemDto>();

        foreach (var payment in payments)
        {
            var transactions = await _paymentTransactionRepository.GetAllPaymentTransactionByPaymentIdAsync(payment.Id);

            result.Add(new VnPayReconciliationItemDto
            {
                OrderId = payment.OrderId,
                PaymentId = payment.Id,
                AfterSaleId = payment.AfterSaleId,
                Purpose = payment.Purpose,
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

    public async Task<VnPayReturnResultDto> GetReturnStatusAsync(
        IEnumerable<KeyValuePair<string, string>> query)
    {
        var parameters = query.ToList();
        var values = parameters.ToDictionary(x => x.Key, x => x.Value);

        var result = new VnPayReturnResultDto
        {
            IsSignatureValid =
                _options.IsConfigured &&
                VnPaySignature.Verify(parameters, _options.HashSecret),
            VnPayResponseCode = values.GetValueOrDefault("vnp_ResponseCode")
        };

        if (!result.IsSignatureValid ||
            !int.TryParse(values.GetValueOrDefault("vnp_TxnRef"), out var transactionId))
        {
            return result;
        }

        var transaction = await _paymentTransactionRepository.GetByIdAsync(transactionId);

        if (transaction == null)
            return result;

        var payment = await _paymentRepository.GetByIdAsync(transaction.PaymentId);

        result.OrderId = payment?.OrderId;
        result.PaymentStatus = payment?.PaymentStatus;

        return result;
    }

    private static VnPayIpnResult Result(string code, string message)
    {
        return new VnPayIpnResult
        {
            RspCode = code,
            Message = message
        };
    }
}
