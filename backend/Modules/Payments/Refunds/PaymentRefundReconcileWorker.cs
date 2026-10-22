using Microsoft.Extensions.Options;

// Lệnh hoàn đã gửi cổng mà chưa có kết quả cuối (timeout, sai chữ ký, VNPay đang xử lý): định kỳ hỏi cổng
// (chỉ đọc). Cùng chu kỳ/backoff/ngưỡng review với đối soát thanh toán (Orders:UnpaidOnline).
// Không bao giờ gửi lại lệnh hoàn, không tự đánh thất bại khi chưa có câu trả lời rõ của cổng.
public class PaymentRefundReconcileWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PaymentRefundReconcileWorker> _logger;
    private readonly TimeSpan _interval;

    public PaymentRefundReconcileWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<UnpaidOrderOptions> options,
        TimeProvider timeProvider,
        ILogger<PaymentRefundReconcileWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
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
                _logger.LogError(ex, "Lỗi khi quét lệnh hoàn tiền cần đối soát.");
            }
        }
    }

    // Một lượt (s15m: tách khỏi vòng timer để test được): mỗi lệnh 1 scope, lỗi một lệnh chỉ ghi log. Trả số lệnh đã hỏi cổng xong.
    internal async Task<int> RunOnceAsync(CancellationToken stoppingToken)
    {
        List<int> refundIds;

        using (var scope = _scopeFactory.CreateScope())
        {
            refundIds = await scope.ServiceProvider
                .GetRequiredService<IPaymentRefundService>()
                .GetDueForProviderCheckAsync(_timeProvider.GetUtcNow().UtcDateTime);
        }

        var checkedCount = 0;
        foreach (var refundId in refundIds)
        {
            stoppingToken.ThrowIfCancellationRequested();

            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider
                    .GetRequiredService<IPaymentRefundService>()
                    .ReconcileWithProviderAsync(refundId, stoppingToken);
                checkedCount++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Không đối soát được lệnh hoàn tiền {RefundId}.", refundId);
            }
        }

        return checkedCount;
    }
}
