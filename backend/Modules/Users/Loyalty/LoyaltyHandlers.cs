using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Phản ứng với sự kiện (outbox, at-least-once): không gọi chéo từ OrderService / PaymentRefundService
public sealed class LoyaltyOrderCompletedHandler(ILoyaltyService loyalty) : IDomainEventHandler<OrderStatusChanged>
{
    // Hoàn tất → cộng điểm; hủy (khách hủy, admin hủy, hết hạn thanh toán) → trả lại điểm đã dùng (s15q)
    public Task HandleAsync(OrderStatusChanged domainEvent, CancellationToken cancellationToken) =>
        domainEvent.To switch
        {
            OrderFulfillmentStatus.Completed => loyalty.AwardForOrderAsync(domainEvent.OrderId, cancellationToken),
            OrderFulfillmentStatus.Cancelled => loyalty.ReturnRedeemedAsync(domainEvent.OrderId, cancellationToken),
            // 2026-11-01 (DF4): giao thất bại, hàng hoàn hết về shop → trả điểm đã dùng như hủy
            OrderFulfillmentStatus.Returned => loyalty.ReturnRedeemedAsync(domainEvent.OrderId, cancellationToken),
            _ => Task.CompletedTask
        };
}

public sealed class LoyaltyRefundCompletedHandler(ILoyaltyService loyalty) : IDomainEventHandler<RefundStatusChanged>
{
    public Task HandleAsync(RefundStatusChanged domainEvent, CancellationToken cancellationToken) =>
        domainEvent.To == PaymentRefundStatus.Completed
            ? loyalty.ApplyRefundAsync(domainEvent.RefundId, cancellationToken)
            : Task.CompletedTask;
}

// Định kỳ: xét hạng hết kỳ (xuống hạng / gia hạn), gán hạng 0 điểm cho khách chưa có hạng, bù đơn hoàn tất bị sót
public sealed class LoyaltyWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<LoyaltyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue("Loyalty:WorkerIntervalMinutes", 60))));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processed = await scope.ServiceProvider.GetRequiredService<ILoyaltyService>().ProcessDueAsync(cancellationToken: stoppingToken);
                if (processed > 0)
                    logger.LogInformation("Loyalty worker processed {Count} item(s).", processed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Loyalty worker run failed.");
            }
        }
    }
}

// GET api/users/{userId}/loyalty — hạng, điểm trong cửa sổ, hạng kế tiếp + điểm còn thiếu, lịch sử điểm (chủ / Admin)
[ApiController]
[Authorize]
public class LoyaltyController(ILoyaltyService loyalty) : ControllerBase
{
    [HttpGet("api/users/{userId:int}/loyalty")]
    [ProducesResponseType<LoyaltyStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int userId, CancellationToken ct) => Ok(await loyalty.GetStatusAsync(userId, ct));

    // Admin chạy ngay việc của LoyaltyWorker (idempotent): bù điểm đơn hoàn tất bị sót, gán hạng 0 điểm, xét hạng hết kỳ.
    // Dùng khi worker nền tắt (BackgroundWorkers:Enabled=false) hoặc sau khi tạo hạng mới.
    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/loyalty/process")]
    [ProducesResponseType<LoyaltyRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Process(CancellationToken ct) => Ok(new LoyaltyRunDto(await loyalty.ProcessDueAsync(cancellationToken: ct)));

    // s15q: Admin cộng / trừ điểm tay (lý do bắt buộc: mẫu "Điều chỉnh điểm thành viên" và/hoặc tự nhập)
    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/users/{userId:int}/loyalty/adjustments")]
    [ProducesResponseType<LoyaltyStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Adjust(int userId, LoyaltyAdjustmentRequest request, CancellationToken ct) =>
        Ok(await loyalty.AdjustAsync(userId, request, ct));
}

// Số khách vừa được tính lại điểm / hạng
public sealed record LoyaltyRunDto(int Processed);
