using System.Collections.Concurrent;

// Điểm mở rộng nhà cung cấp hóa đơn điện tử (VNPT, Viettel S-Invoice, MISA meInvoice, BKAV…). Thêm nhà cung cấp = 1 class
// + giá trị EInvoice:Provider + DI. Adapter thật cần MST, chữ ký số, hợp đồng (chưa có) → hiện chỉ có FakeEInvoiceProvider.
public interface IEInvoiceProvider
{
    string Code { get; }

    // Idempotent theo request.Reference: gọi lại cùng mã trả hóa đơn đã phát hành, không tạo hóa đơn mới
    Task<EInvoiceIssueResult> IssueAsync(EInvoiceIssueRequest request, CancellationToken cancellationToken);

    // Đối soát sau lỗi / worker chết giữa chừng: đã phát hành theo mã tham chiếu chưa (null = chưa)
    Task<EInvoiceIssueResult?> FindByReferenceAsync(string reference, CancellationToken cancellationToken);

    Task CancelAsync(string invoiceNo, string reason, CancellationToken cancellationToken);
}

public sealed record EInvoiceIssueRequest(
    string Reference,
    string Currency,
    decimal TotalAmount,
    decimal AmountBeforeTax,
    decimal TaxAmount,
    decimal? VatRatePercent,
    InvoiceBuyerType BuyerType,
    string BuyerName,
    string? BuyerEmail,
    string? BuyerAddress,
    string? BuyerTaxCode,
    IReadOnlyList<SalesInvoiceLine> Lines,
    // I2: người bán + mẫu số / ký hiệu / loại hóa đơn từ hồ sơ phát hành
    string? SellerName = null,
    string? SellerTaxCode = null,
    string? SellerAddress = null,
    string? TemplateCode = null,
    string? Series = null,
    InvoiceKind Kind = InvoiceKind.Standard);

public sealed record EInvoiceIssueResult(string InvoiceNo, string Series, string LookupCode, DateTime IssuedAt);

// Lỗi do dữ liệu (MST sai, thiếu thông tin…): thử lại vô ích → cần kế toán; lỗi khác (mạng, 5xx) → thử lại có backoff
public sealed class EInvoiceRejectedException(string message) : Exception(message);

public class EInvoiceOptions
{
    public const string SectionName = "EInvoice";

    // "" = chưa có nhà cung cấp (hóa đơn nằm chờ, kế toán thấy danh sách) | "Fake" (chỉ Development)
    public string? Provider { get; set; }
    public int MaxAttempts { get; set; } = 6;
    public int WorkerIntervalMinutes { get; set; } = 5;
    public int BatchSize { get; set; } = 20;
    public int LockMinutes { get; set; } = 5;
}

// Nhà cung cấp giả (dev / test): số hóa đơn tăng dần theo phiên, idempotent theo Reference như nhà cung cấp thật.
// Chỉ đăng ký được ở Development (fail closed — không bao giờ "phát hành" hóa đơn giả ở môi trường thật).
public sealed class FakeEInvoiceProvider : IEInvoiceProvider
{
    private int _sequence;
    private readonly ConcurrentDictionary<string, EInvoiceIssueResult> _issued = new();

    public string Code => "Fake";

    // Test: lỗi tạm thời / lỗi dữ liệu ở lần gọi kế tiếp
    public int FailNextTransient { get; set; }
    public bool RejectNext { get; set; }
    public List<string> Cancelled { get; } = [];
    public int IssueCalls => _issueCalls;
    private int _issueCalls;

    public Task<EInvoiceIssueResult> IssueAsync(EInvoiceIssueRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _issueCalls);
        if (FailNextTransient > 0)
        {
            FailNextTransient--;
            throw new HttpRequestException("e-invoice provider unavailable (fake)");
        }
        if (RejectNext)
        {
            RejectNext = false;
            throw new EInvoiceRejectedException("MST người mua không hợp lệ (fake)");
        }
        return Task.FromResult(_issued.GetOrAdd(request.Reference, _ =>
        {
            var number = Interlocked.Increment(ref _sequence);
            return new EInvoiceIssueResult(number.ToString("D7"), "1C26TFK", $"FAKE-{request.Reference}", DateTime.UtcNow);
        }));
    }

    public Task<EInvoiceIssueResult?> FindByReferenceAsync(string reference, CancellationToken cancellationToken) =>
        Task.FromResult(_issued.TryGetValue(reference, out var result) ? result : null);

    public Task CancelAsync(string invoiceNo, string reason, CancellationToken cancellationToken)
    {
        lock (Cancelled)
            Cancelled.Add(invoiceNo);
        return Task.CompletedTask;
    }
}
