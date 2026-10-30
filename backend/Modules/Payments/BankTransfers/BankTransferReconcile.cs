using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

// Đối soát CHỦ ĐỘNG giao dịch ngân hàng (user 2026-10-30): webhook SePay chậm / mất → hệ thống tự hỏi nhà cung cấp danh sách giao dịch gần đây
// rồi ghi vào ĐÚNG luồng webhook (BankTransferNotificationService.RecordAsync: một lần / id giao dịch → sự kiện → POS khớp mã).
// Một bộ đối soát chung; mỗi nhà cung cấp là một IBankTransactionSource (thêm nguồn = thêm class, không sửa bộ đối soát).
// Tốn ít tài nguyên: worker mặc định tắt, chỉ gọi khi có người đang chờ tiền (IAwaitingBankTransfers), một lệnh HTTP / nguồn / lượt.
public class BankTransferPollOptions
{
    public const string SectionName = "SePay:Poll";
    public bool Enabled { get; set; }
    public int IntervalSeconds { get; set; } = 60;
    // Lấy giao dịch trong N phút gần nhất (đủ phủ yêu cầu chờ + tiền về muộn)
    public int LookbackMinutes { get; set; } = 60;
}

// Nguồn giao dịch ngân hàng (SePay, sau này ngân hàng / nhà cung cấp khác). Trả giao dịch theo dạng payload webhook SePay để dùng chung RecordAsync.
public interface IBankTransactionSource
{
    string Name { get; }
    bool IsConfigured { get; }
    Task<IReadOnlyList<SePayWebhookPayload>> RecentAsync(DateTime sinceUtc, CancellationToken ct = default);
}

// Có ai đang chờ tiền chuyển khoản không (module POS trả lời). Mặc định không → worker không gọi nhà cung cấp.
public interface IAwaitingBankTransfers
{
    Task<bool> AnyAsync(CancellationToken ct = default);
}

public sealed class NoAwaitingBankTransfers : IAwaitingBankTransfers
{
    public Task<bool> AnyAsync(CancellationToken ct = default) => Task.FromResult(false);
}

public interface IBankTransferReconciler
{
    // Hỏi mọi nguồn đã cấu hình, ghi giao dịch mới → số giao dịch mới. Lỗi một nguồn chỉ ghi log (không chặn nguồn khác / người gọi)
    Task<int> PollAsync(CancellationToken ct = default);
}

public sealed class BankTransferReconciler(IEnumerable<IBankTransactionSource> sources, IBankTransferNotificationService notifications,
    IOptions<BankTransferPollOptions> options, TimeProvider time, ILogger<BankTransferReconciler> logger) : IBankTransferReconciler
{
    public async Task<int> PollAsync(CancellationToken ct = default)
    {
        var since = time.GetUtcNow().UtcDateTime.AddMinutes(-Math.Max(5, options.Value.LookbackMinutes));
        var added = 0;
        foreach (var source in sources.Where(x => x.IsConfigured))
        {
            try
            {
                foreach (var payload in await source.RecentAsync(since, ct))
                    if (payload.Id > 0 && await notifications.RecordAsync(payload, JsonSerializer.Serialize(payload), ct))
                        added++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Đối soát giao dịch ngân hàng từ {Source} lỗi.", source.Name);
            }
        }
        if (added > 0)
            logger.LogInformation("Đối soát chủ động: {Count} giao dịch ngân hàng mới.", added);
        return added;
    }
}

public sealed class BankTransferReconcileWorker(IServiceScopeFactory scopes, IOptions<BankTransferPollOptions> options,
    ILogger<BankTransferReconcileWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(15, options.Value.IntervalSeconds)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<IAwaitingBankTransfers>().AnyAsync(stoppingToken))
                    await scope.ServiceProvider.GetRequiredService<IBankTransferReconciler>().PollAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Worker đối soát chuyển khoản lỗi.");
            }
        }
    }
}

// SePay User API: GET {ApiBaseUrl}/userapi/transactions/list?account_number=&transaction_date_min=&limit= , header Authorization: Bearer <API token>.
// ⚠️ Tên trường theo tài liệu SePay (developer.sepay.vn, "API giao dịch") — kiểm lại khi có API token thật (live check chỉ đọc).
public sealed class SePayTransactionSource(HttpClient http, IOptions<SePayOptions> options) : IBankTransactionSource
{
    private static readonly TimeZoneInfo Vietnam = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
    public string Name => "SEPAY";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ApiToken) && !string.IsNullOrWhiteSpace(options.Value.BankAccountNumber);

    public async Task<IReadOnlyList<SePayWebhookPayload>> RecentAsync(DateTime sinceUtc, CancellationToken ct = default)
    {
        var o = options.Value;
        var since = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc), Vietnam).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var url = $"{o.ApiBaseUrl.TrimEnd('/')}/userapi/transactions/list?account_number={Uri.EscapeDataString(o.BankAccountNumber!)}" +
                  $"&transaction_date_min={Uri.EscapeDataString(since)}&limit=200";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiToken);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var body = await JsonSerializer.DeserializeAsync<SePayTransactionList>(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return (body?.Transactions ?? []).Select(SePayTransactionRules.ToPayload).Where(x => x != null).Select(x => x!).ToList();
    }
}

public sealed class SePayTransactionList
{
    [JsonPropertyName("transactions")] public List<SePayApiTransaction>? Transactions { get; set; }
}

public sealed class SePayApiTransaction
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("bank_brand_name")] public string? BankBrandName { get; set; }
    [JsonPropertyName("account_number")] public string? AccountNumber { get; set; }
    [JsonPropertyName("transaction_date")] public string? TransactionDate { get; set; }
    [JsonPropertyName("amount_out")] public string? AmountOut { get; set; }
    [JsonPropertyName("amount_in")] public string? AmountIn { get; set; }
    [JsonPropertyName("accumulated")] public string? Accumulated { get; set; }
    [JsonPropertyName("transaction_content")] public string? Content { get; set; }
    [JsonPropertyName("reference_number")] public string? ReferenceNumber { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("sub_account")] public string? SubAccount { get; set; }
}

public static class SePayTransactionRules
{
    // API trả số tiền dạng chuỗi ("150000.00"); giao dịch vào: amount_in > 0. Id không đọc được → bỏ qua
    public static SePayWebhookPayload? ToPayload(SePayApiTransaction x)
    {
        if (!long.TryParse(x.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || id <= 0)
            return null;
        var amountIn = Amount(x.AmountIn);
        var incoming = amountIn > 0;
        return new SePayWebhookPayload
        {
            Id = id, Gateway = x.BankBrandName, TransactionDate = x.TransactionDate, AccountNumber = x.AccountNumber, SubAccount = x.SubAccount,
            Code = x.Code, Content = x.Content, TransferType = incoming ? "in" : "out", TransferAmount = incoming ? amountIn : Amount(x.AmountOut),
            Accumulated = Amount(x.Accumulated), ReferenceCode = x.ReferenceNumber, Description = "SePay API (đối soát chủ động)"
        };
    }

    private static decimal Amount(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : 0m;

    // Chuyển khoản tay: mã giao dịch thu ngân nhập khớp mã tham chiếu ngân hàng hoặc nằm trong nội dung chuyển khoản (≥ 6 ký tự)
    public static bool ReferenceMatches(string reference, string? referenceCode, string? content) =>
        string.Equals(referenceCode?.Trim(), reference, StringComparison.OrdinalIgnoreCase)
        || (reference.Length >= 6 && content != null && content.Contains(reference, StringComparison.OrdinalIgnoreCase));
}
