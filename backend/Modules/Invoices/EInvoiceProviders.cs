using System.Collections.Concurrent;

// OF9: module bán hàng cho biết thời điểm chuyển quyền sở hữu của đơn khi khác lúc phát hành (POS offline: giờ bán tại máy).
// Mặc định (không module nào ghi đè) = null → ngày hóa đơn là lúc phát hành như trước.
public interface IInvoiceSaleTime
{
    Task<DateTime?> SoldAtAsync(int orderId, CancellationToken cancellationToken);
}

public sealed class NoInvoiceSaleTime : IInvoiceSaleTime
{
    public Task<DateTime?> SoldAtAsync(int orderId, CancellationToken cancellationToken) => Task.FromResult<DateTime?>(null);
}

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

    // E5: hóa đơn điều chỉnh / thay thế qua API. Adapter chưa hỗ trợ → mặc định false → hệ thống chuyển kế toán làm tay
    bool SupportsAdjustments => false;

    // Idempotent theo request.Reference (như phát hành)
    Task<EInvoiceIssueResult> AdjustAsync(EInvoiceAdjustRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"Nhà cung cấp {Code} chưa hỗ trợ hóa đơn điều chỉnh qua API.");

    Task<EInvoiceIssueResult?> FindAdjustmentByReferenceAsync(string reference, CancellationToken cancellationToken) =>
        Task.FromResult<EInvoiceIssueResult?>(null);
}

// E5: điều chỉnh (tiền có dấu, âm = giảm) hoặc thay thế (dòng đầy đủ của hóa đơn mới) cho một hóa đơn gốc đã phát hành
public sealed record EInvoiceAdjustRequest(
    string Reference,
    SalesInvoiceAdjustmentKind Kind,
    string OriginalInvoiceNo,
    string? OriginalSeries,
    DateTime? OriginalIssuedAt,
    string Reason,
    string Currency,
    decimal TotalAmount,
    decimal AmountBeforeTax,
    decimal TaxAmount,
    InvoiceBuyerType BuyerType,
    string BuyerName,
    string? BuyerEmail,
    string? BuyerAddress,
    string? BuyerTaxCode,
    IReadOnlyList<SalesInvoiceLine> Lines,
    string? SellerName,
    string? SellerTaxCode,
    string? SellerAddress);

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
    InvoiceKind Kind = InvoiceKind.Standard,
    // OF9: ngày hóa đơn = thời điểm chuyển quyền sở hữu (NĐ 123/2020 sửa bởi NĐ 70/2025); null = lúc phát hành
    DateTime? SoldAt = null);

public sealed record EInvoiceIssueResult(string InvoiceNo, string Series, string LookupCode, DateTime IssuedAt);

// Lỗi do dữ liệu (MST sai, thiếu thông tin…): thử lại vô ích → cần kế toán; lỗi khác (mạng, 5xx) → thử lại có backoff
public sealed class EInvoiceRejectedException(string message) : Exception(message);

// Chọn adapter: mã trong hồ sơ phát hành, không ghi thì EInvoice:Provider (một chỗ cho hóa đơn gốc và điều chỉnh)
public sealed class EInvoiceProviderSelector(IEnumerable<IEInvoiceProvider> providers, Microsoft.Extensions.Options.IOptions<EInvoiceOptions> options)
{
    public IEInvoiceProvider? Default => For(null);

    // Có adapter nào được đăng ký không (mỗi hồ sơ phát hành có thể tự chọn nhà cung cấp)
    public bool AnyRegistered => providers.Any();

    public IEInvoiceProvider? For(string? profileProvider)
    {
        var code = string.IsNullOrWhiteSpace(profileProvider) ? options.Value.Provider : profileProvider;
        return string.IsNullOrWhiteSpace(code) ? null
            : providers.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
    }
}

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
    // Test: ngoại lệ tùy chọn ở lần gọi kế tiếp (vd. timeout HttpClient là TaskCanceledException)
    public Func<Exception>? FailNextWith { get; set; }
    public List<string> Cancelled { get; } = [];
    public int IssueCalls => _issueCalls;
    private int _issueCalls;
    // Test: yêu cầu phát hành gần nhất (kiểm ngày hóa đơn gửi đi)
    public EInvoiceIssueRequest? LastRequest { get; private set; }

    public Task<EInvoiceIssueResult> IssueAsync(EInvoiceIssueRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _issueCalls);
        LastRequest = request;
        if (FailNextWith is { } failure)
        {
            FailNextWith = null;
            throw failure();
        }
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

    // E5 giả: idempotent theo Reference; test bật lỗi dữ liệu ở lần điều chỉnh kế tiếp
    public bool SupportsAdjustments => true;
    public bool RejectNextAdjustment { get; set; }
    public List<EInvoiceAdjustRequest> Adjustments { get; } = [];

    public Task<EInvoiceIssueResult> AdjustAsync(EInvoiceAdjustRequest request, CancellationToken cancellationToken)
    {
        if (RejectNextAdjustment)
        {
            RejectNextAdjustment = false;
            throw new EInvoiceRejectedException("Hóa đơn gốc không cho điều chỉnh (fake)");
        }
        lock (Adjustments)
            Adjustments.Add(request);
        return Task.FromResult(_issued.GetOrAdd(request.Reference, _ =>
            new EInvoiceIssueResult(Interlocked.Increment(ref _sequence).ToString("D7"), "1C26TFK", $"FAKE-{request.Reference}", DateTime.UtcNow)));
    }

    public Task<EInvoiceIssueResult?> FindAdjustmentByReferenceAsync(string reference, CancellationToken cancellationToken) =>
        Task.FromResult(_issued.TryGetValue(reference, out var result) ? result : null);
}
