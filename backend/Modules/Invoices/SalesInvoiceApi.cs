using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

public class SalesInvoiceQueryDto
{
    public SalesInvoiceStatus? Status { get; set; }
    public int? OrderId { get; set; }
    // Lỗi / cần xem / cần điều chỉnh — màn hình theo dõi của kế toán
    public bool? NeedsAttention { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class SalesInvoiceDto
{
    public int InvoiceId { get; set; }
    public int OrderId { get; set; }
    public string Reference { get; set; } = "";
    public SalesInvoiceStatus Status { get; set; }
    public string? ProviderCode { get; set; }
    public string? InvoiceNo { get; set; }
    public string? Series { get; set; }
    public string? LookupCode { get; set; }
    public DateTime? IssuedAt { get; set; }
    public string Currency { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public decimal AmountBeforeTax { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal? VatRatePercent { get; set; }
    public InvoiceKind Kind { get; set; }
    public int? IssuerProfileId { get; set; }
    public InvoiceBuyerType BuyerType { get; set; }
    public string BuyerName { get; set; } = "";
    public string? BuyerTaxCode { get; set; }
    public string? BuyerAddress { get; set; }
    public string? BuyerEmail { get; set; }
    public List<SalesInvoiceLine> Lines { get; set; } = [];
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public DateTime? ReviewRequiredAt { get; set; }
    public DateTime? AdjustmentRequiredAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public DateTime CreatedAt { get; set; }
}

// Khách chỉ thấy hóa đơn đã phát hành (số, ký hiệu, mã tra cứu)
public class CustomerInvoiceDto
{
    public int OrderId { get; set; }
    public InvoiceBuyerType BuyerType { get; set; }
    public string BuyerName { get; set; } = "";
    public string? BuyerTaxCode { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string? Series { get; set; }
    public string? LookupCode { get; set; }
    public DateTime? IssuedAt { get; set; }
    public decimal TotalAmount { get; set; }
    public string Currency { get; set; } = "";
    // Hóa đơn điều chỉnh (hoàn tiền / trả hàng) và thay thế đã phát hành cho hóa đơn này — khách xem được số mới
    public List<CustomerInvoiceAdjustmentDto> Adjustments { get; set; } = [];
}

public class CustomerInvoiceAdjustmentDto
{
    public SalesInvoiceAdjustmentKind Kind { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string? Series { get; set; }
    public string? LookupCode { get; set; }
    public DateTime? IssuedAt { get; set; }
    // Âm = điều chỉnh giảm
    public decimal TotalAmount { get; set; }
}

public class CancelSalesInvoiceDto
{
    // s15k: chọn mẫu lý do và/hoặc tự nhập (ít nhất một)
    public int? ReasonTemplateId { get; set; }
    [StringLength(500)] public string? Reason { get; set; }
}

// Sự kiện (outbox, at-least-once) → không gọi chéo từ OrderService / PaymentRefundService
public sealed class SalesInvoiceOrderDeliveredHandler(ISalesInvoiceService invoices) : IDomainEventHandler<OrderStatusChanged>
{
    public Task HandleAsync(OrderStatusChanged domainEvent, CancellationToken cancellationToken) =>
        SalesInvoiceTimingRules.IsDue(domainEvent.To) ? invoices.EnsureForOrderAsync(domainEvent.OrderId, InvoiceTrigger.OrderDelivered, cancellationToken) : Task.CompletedTask;
}

// Đơn tại quầy: lập theo cách lập của hồ sơ cửa hàng (InvoiceIssuePolicy)
public sealed class SalesInvoiceCounterSaleHandler(ISalesInvoiceService invoices) : IDomainEventHandler<CounterSaleCompleted>
{
    public Task HandleAsync(CounterSaleCompleted domainEvent, CancellationToken cancellationToken) =>
        invoices.EnsureForOrderAsync(domainEvent.OrderId, InvoiceTrigger.CounterSaleCompleted, cancellationToken);
}

// E5: hoàn tiền xong → hóa đơn điều chỉnh (tự động qua adapter, lỗi thì làm tay có theo dõi)
public sealed class SalesInvoiceRefundCompletedHandler(ISalesInvoiceAdjustmentService adjustments) : IDomainEventHandler<RefundStatusChanged>
{
    public Task HandleAsync(RefundStatusChanged domainEvent, CancellationToken cancellationToken) =>
        domainEvent.To == PaymentRefundStatus.Completed
            ? adjustments.RecordRefundAsync(domainEvent.RefundId, cancellationToken)
            : Task.CompletedTask;
}

// Phát hành định kỳ (Pending / Failed tới hạn, Issuing quá hạn khóa); nhiều instance an toàn nhờ claim có điều kiện
public sealed class SalesInvoiceWorker(IServiceScopeFactory scopeFactory, Microsoft.Extensions.Options.IOptions<EInvoiceOptions> options, ILogger<SalesInvoiceWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.WorkerIntervalMinutes)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var issued = await scope.ServiceProvider.GetRequiredService<ISalesInvoiceService>().ProcessDueAsync(stoppingToken);
                var adjusted = await scope.ServiceProvider.GetRequiredService<ISalesInvoiceAdjustmentService>().ProcessDueAsync(stoppingToken);
                if (issued > 0 || adjusted > 0)
                    logger.LogInformation("Sales invoice worker issued {Count} invoice(s), {Adjusted} adjustment(s).", issued, adjusted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sales invoice worker run failed.");
            }
        }
    }
}

// Kế toán (role Admin): theo dõi + xử lý ngoại lệ (quyết định user §12.8)
[ApiController]
[Route("api/admin/sales-invoices")]
// s15v E6c: kế toán (Accountant) cùng Admin xử lý hóa đơn
[Authorize(Roles = "Admin," + InvoiceSeriesRules.AccountantRole)]
public class SalesInvoicesController(ISalesInvoiceService invoices, ISalesInvoiceAdjustmentService adjustments) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<SalesInvoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] SalesInvoiceQueryDto query, CancellationToken ct) => Ok(await invoices.QueryAsync(query, ct));

    [HttpGet("{id:int}")]
    [ProducesResponseType<SalesInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await invoices.GetAsync(id, ct));

    // Tạo + phát hành tay cho đơn đã tới thời điểm lập (sự kiện bị sót, đơn trước P6)
    [HttpPost("orders/{orderId:int}")]
    [ProducesResponseType<SalesInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateForOrder(int orderId, CancellationToken ct) => Ok(await invoices.CreateForOrderAsync(orderId, ct));

    [HttpPost("{id:int}/retry")]
    [ProducesResponseType<SalesInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Retry(int id, CancellationToken ct) => Ok(await invoices.RetryAsync(id, ct));

    [HttpPut("{id:int}/buyer")]
    [ProducesResponseType<SalesInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateBuyer(int id, InvoiceBuyerDto dto, CancellationToken ct) => Ok(await invoices.UpdateBuyerAsync(id, dto, ct));

    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType<SalesInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(int id, CancelSalesInvoiceDto dto, CancellationToken ct) => Ok(await invoices.CancelAsync(id, new ReasonInput(dto.ReasonTemplateId, dto.Reason), ct));

    // Chạy ngay việc của worker (khi BackgroundWorkers:Enabled = false)
    [HttpPost("process")]
    [ProducesResponseType<InvoiceRunDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Process(CancellationToken ct)
    {
        var issued = await invoices.ProcessDueAsync(ct);
        return Ok(new InvoiceRunDto(issued, await adjustments.ProcessDueAsync(ct)));
    }
}

[ApiController]
[Authorize]
public class MyInvoiceController(ISalesInvoiceService invoices) : ControllerBase
{
    [HttpGet("api/Order/me/{orderId:int}/invoice")]
    [ProducesResponseType<CustomerInvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int orderId, CancellationToken ct) => Ok(await invoices.GetForMyOrderAsync(orderId, ct));
}

// Một lượt chạy tay: số hóa đơn đã phát hành + số hóa đơn điều chỉnh đã xử lý
public sealed record InvoiceRunDto(int Issued, int Adjusted);
