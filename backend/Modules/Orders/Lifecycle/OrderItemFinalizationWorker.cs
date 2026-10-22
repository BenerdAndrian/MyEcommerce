using Microsoft.Extensions.Options;

// Định kỳ tự xác nhận item hết hạn after-sale (AfterSales.RequestWindowDays, mặc định 15 ngày từ lúc giao) và chốt lượt promotion
// (decision 8). Mỗi order một transaction; order lỗi được log và thử lại ở lượt sau.
public class OrderItemFinalizationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OrderItemFinalizationWorker> _logger;
    private readonly TimeSpan _interval;

    public OrderItemFinalizationWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<AfterSalesWindowOptions> options,
        ILogger<OrderItemFinalizationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.FinalizationIntervalMinutes));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Không chạy ngay lúc khởi động: để app/DB lên xong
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
                _logger.LogError(ex, "Lỗi khi chốt vòng đời item.");
            }
        }
    }

    // Một lượt (s15l: tách khỏi vòng timer để test được): mỗi order 1 scope + transaction, order lỗi chỉ ghi log;
    // sau đó đánh dấu yêu cầu after-sale quá hạn bàn giao hàng trả (policy 7.2). Trả số order đã chốt.
    internal async Task<int> RunOnceAsync(CancellationToken stoppingToken)
    {
        List<int> orderIds;

        using (var scope = _scopeFactory.CreateScope())
        {
            orderIds = await scope.ServiceProvider
                .GetRequiredService<IOrderItemLifecycleService>()
                .GetDueOrderIdsAsync();
        }

        var finalized = 0;
        foreach (var orderId in orderIds)
        {
            stoppingToken.ThrowIfCancellationRequested();

            try
            {
                using var scope = _scopeFactory.CreateScope();

                await scope.ServiceProvider
                    .GetRequiredService<IOrderItemLifecycleService>()
                    .FinalizeDueOrderAsync(orderId, stoppingToken);
                finalized++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Không chốt được vòng đời item của order {OrderId}.", orderId);
            }
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            var flagged = await scope.ServiceProvider
                .GetRequiredService<IAfterSalesService>()
                .FlagOverdueReturnHandoversAsync(stoppingToken);

            if (flagged > 0)
                _logger.LogInformation("Đánh dấu {Count} yêu cầu after-sale quá hạn bàn giao hàng trả.", flagged);
        }

        return finalized;
    }
}
