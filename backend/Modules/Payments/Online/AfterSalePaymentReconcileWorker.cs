using Microsoft.Extensions.Options;

// Khoản thu after-sale (chênh lệch đổi hàng / phí ship nhận lại hàng) mất callback: truy vấn cổng các giao dịch có link
// đã hết hạn. Cùng chu kỳ/backoff/ngưỡng review với đối soát đơn chưa thanh toán (Orders:UnpaidOnline).
// Không hủy gì: chưa thanh toán thì khách mở link mới; chưa rõ thì thử lại theo backoff rồi chuyển admin.
public class AfterSalePaymentReconcileWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AfterSalePaymentReconcileWorker> _logger;
    private readonly TimeSpan _interval;

    public AfterSalePaymentReconcileWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<UnpaidOrderOptions> options,
        TimeProvider timeProvider,
        ILogger<AfterSalePaymentReconcileWorker> logger)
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
                List<int> paymentIds;

                using (var scope = _scopeFactory.CreateScope())
                {
                    paymentIds = await scope.ServiceProvider
                        .GetRequiredService<IOnlinePaymentService>()
                        .GetAfterSalePaymentIdsDueForReconcileAsync(_timeProvider.GetUtcNow().UtcDateTime);
                }

                foreach (var paymentId in paymentIds)
                {
                    stoppingToken.ThrowIfCancellationRequested();

                    try
                    {
                        // Mỗi khoản 1 scope: lỗi khoản này không ảnh hưởng khoản khác
                        using var scope = _scopeFactory.CreateScope();
                        await scope.ServiceProvider
                            .GetRequiredService<IOnlinePaymentService>()
                            .ReconcileAfterSalePaymentAsync(paymentId, _timeProvider.GetUtcNow().UtcDateTime, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Không đối soát được khoản thu after-sale {PaymentId}.", paymentId);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi quét khoản thu after-sale cần đối soát.");
            }
        }
    }
}
