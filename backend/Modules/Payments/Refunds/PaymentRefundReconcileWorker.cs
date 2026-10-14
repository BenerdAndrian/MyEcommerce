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
                List<int> refundIds;

                using (var scope = _scopeFactory.CreateScope())
                {
                    refundIds = await scope.ServiceProvider
                        .GetRequiredService<IPaymentRefundService>()
                        .GetDueForProviderCheckAsync(_timeProvider.GetUtcNow().UtcDateTime);
                }

                foreach (var refundId in refundIds)
                {
                    stoppingToken.ThrowIfCancellationRequested();

                    try
                    {
                        // Mỗi lệnh 1 scope: lỗi lệnh này không ảnh hưởng lệnh khác
                        using var scope = _scopeFactory.CreateScope();
                        await scope.ServiceProvider
                            .GetRequiredService<IPaymentRefundService>()
                            .ReconcileWithProviderAsync(refundId, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Không đối soát được lệnh hoàn tiền {RefundId}.", refundId);
                    }
                }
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
}
