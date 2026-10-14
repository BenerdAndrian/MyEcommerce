using System.Globalization;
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

public interface IVnPayService
{
    // Tạo URL thanh toán cho payment Pending của order (mỗi lần tạo = 1 PaymentTransaction)
    Task<string> CreatePaymentUrlAsync(int orderId, string clientIp);

    // IPN server-to-server của VNPay: nguồn duy nhất xác nhận thanh toán
    Task<VnPayIpnResult> HandleIpnAsync(IEnumerable<KeyValuePair<string, string>> query);

    // Redirect của trình duyệt: chỉ đọc trạng thái trong DB, không xác nhận thanh toán
    Task<VnPayReturnResultDto> GetReturnStatusAsync(IEnumerable<KeyValuePair<string, string>> query);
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

    public VnPayService(
        IOptions<VnPayOptions> options,
        IPaymentRepository paymentRepository,
        IPaymentMethodRepository paymentMethodRepository,
        IPaymentTransactionRepository paymentTransactionRepository,
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        ILogger<VnPayService> logger,
        IPaymentRefundService paymentRefundService)
    {
        _paymentRefundService = paymentRefundService;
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
            CreatedAt = DateTime.UtcNow
        };

        await _paymentTransactionRepository.AddAsync(transaction);
        await _unitOfWork.SaveChangesAsync();

        // VNPay dùng giờ Việt Nam (GMT+7)
        var now = DateTime.UtcNow.AddHours(7);

        var parameters = new Dictionary<string, string>
        {
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_Amount"] = ((long)(payment.Amount * 100)).ToString(CultureInfo.InvariantCulture),
            ["vnp_CurrCode"] = "VND",
            ["vnp_TxnRef"] = transaction.Id.ToString(CultureInfo.InvariantCulture),
            ["vnp_OrderInfo"] = $"Thanh toan don hang {orderId}",
            ["vnp_OrderType"] = "other",
            ["vnp_Locale"] = "vn",
            ["vnp_ReturnUrl"] = _options.ReturnUrl,
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(clientIp) ? "127.0.0.1" : clientIp,
            ["vnp_CreateDate"] = now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["vnp_ExpireDate"] = now.AddMinutes(_options.ExpireMinutes)
                .ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)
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

        var providerTransactionNo = values.GetValueOrDefault("vnp_TransactionNo");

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

        var order = await _orderRepository.GetByIdAsync(payment.OrderId);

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

    private async Task<string> OrderCurrencyAsync(int orderId) =>
        (await _orderRepository.GetByIdAsync(orderId))?.Currency ?? "VND";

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
