using es;
using Microsoft.Extensions.Options;

// Đơn thanh toán online (VNPay) không được thanh toán trước Order.PaymentExpiresAt bị hủy tự động
// để trả tồn kho và lượt promotion đang giữ chỗ. Timeout hiện hành là BusinessSetting
// "Orders.UnpaidOnlineTimeoutMinutes" (admin đổi được; chốt 60 phút), chốt vào đơn lúc tạo.
// Section "Orders:UnpaidOnline" chỉ còn chu kỳ worker, grace và fallback cho đơn cũ.
public class UnpaidOrderOptions
{
    public const string SectionName = "Orders:UnpaidOnline";

    // Chỉ cho đơn tạo trước khi có PaymentExpiresAt: tuổi tối thiểu (tính từ lúc đặt) trước khi hủy
    public int TimeoutMinutes { get; set; } = 60;

    // Không hủy nếu vừa tạo URL thanh toán trong khoảng này (khách có thể đang thanh toán;
    // phải >= VnPay:ExpireMinutes, mặc định 15). Hết grace vẫn QueryDR VNPay trước khi hủy.
    public int ActivePaymentGraceMinutes { get; set; } = 20;

    public int IntervalMinutes { get; set; } = 5;

    // QueryDR chưa chắc chắn: thử lại sau IntervalMinutes x 2^(n-1), tối đa ReconcileMaxBackoffMinutes;
    // sau ReconcileReviewAfterAttempts lần thì đánh dấu cần admin xem (vẫn tiếp tục thử, không hủy mù)
    public int ReconcileMaxBackoffMinutes { get; set; } = 60;

    public int ReconcileReviewAfterAttempts { get; set; } = 6;
}

public static class UnpaidOrderExpiryRules
{
    // QueryDR chưa chắc chắn: tăng số lần thử, ghi lý do (không secret), hẹn lần sau; true = vừa đủ ngưỡng
    // cần admin xem. Dùng chung cho payment của đơn và khoản thu after-sale. Caller SaveChanges.
    public static bool RecordUnresolved(es.Payment payment, string reason, DateTime now, UnpaidOrderOptions options)
    {
        payment.ReconcileAttempts++;
        payment.LastReconcileResult = reason.Length > 200 ? reason[..200] : reason;
        payment.NextReconcileAt = now + ReconcileBackoff(payment.ReconcileAttempts, options);

        if (payment.ReconcileReviewRequiredAt != null ||
            payment.ReconcileAttempts < Math.Max(1, options.ReconcileReviewAfterAttempts))
        {
            return false;
        }

        payment.ReconcileReviewRequiredAt = now;
        return true;
    }

    // Khoảng chờ trước lần QueryDR thứ attempts + 1 (attempts >= 1)
    public static TimeSpan ReconcileBackoff(int attempts, UnpaidOrderOptions options)
    {
        var interval = Math.Max(1, options.IntervalMinutes);
        var cap = Math.Max(interval, options.ReconcileMaxBackoffMinutes);
        var exponent = Math.Clamp(attempts - 1, 0, 20);
        return TimeSpan.FromMinutes(Math.Min(cap, interval * Math.Pow(2, exponent)));
    }

    public static bool ShouldExpire(
        Order order,
        Payment payment,
        PaymentMethods paymentMethod,
        IEnumerable<PaymentTransaction> transactions,
        DateTime now,
        UnpaidOrderOptions options)
    {
        // COD không trả trước nên không hết hạn; đơn đã xác nhận/hủy/đã trả thì không đụng
        if (paymentMethod.PaymentMethodType != PaymentMethodType.Online ||
            payment.PaymentStatus != PaymentStatus.Pending ||
            order.PaymentStatus == PaymentStatus.Paid ||
            order.OrderFulfillmentStatus != OrderFulfillmentStatus.PendingConfirmation)
        {
            return false;
        }

        var expiresAt = order.PaymentExpiresAt ?? order.CreatedAt.AddMinutes(options.TimeoutMinutes);

        if (now < expiresAt)
            return false;

        var graceStart = now.AddMinutes(-options.ActivePaymentGraceMinutes);

        return !transactions.Any(x =>
            x.PaymentStatus == PaymentStatus.Pending &&
            x.CreatedAt > graceStart);
    }
}

// Mỗi lượt: lấy danh sách đơn quá hạn, hủy từng đơn trong scope riêng (lỗi đơn này không ảnh hưởng đơn khác)
public class UnpaidOrderExpiryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<UnpaidOrderExpiryWorker> _logger;
    private readonly TimeSpan _interval;

    public UnpaidOrderExpiryWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<UnpaidOrderOptions> options,
        ILogger<UnpaidOrderExpiryWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi quét đơn quá hạn thanh toán.");
            }
        }
    }

    // Một lượt (s15l: tách khỏi vòng timer để test được): mỗi đơn 1 scope, lỗi một đơn chỉ ghi log. Trả số đơn đã hủy.
    internal async Task<int> RunOnceAsync(CancellationToken stoppingToken)
    {
        List<int> orderIds;

        using (var scope = _scopeFactory.CreateScope())
        {
            orderIds = await scope.ServiceProvider
                .GetRequiredService<IOrderService>()
                .GetExpirableUnpaidOrderIdsAsync();
        }

        var expired = 0;
        foreach (var orderId in orderIds)
        {
            stoppingToken.ThrowIfCancellationRequested();

            try
            {
                using var scope = _scopeFactory.CreateScope();

                if (await scope.ServiceProvider
                        .GetRequiredService<IOrderService>()
                        .ExpireUnpaidOrderAsync(orderId, stoppingToken))
                {
                    expired++;
                    _logger.LogInformation("Đã hủy đơn {OrderId} do quá hạn thanh toán online.", orderId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Không hủy được đơn quá hạn thanh toán {OrderId}.", orderId);
            }
        }

        return expired;
    }
}
