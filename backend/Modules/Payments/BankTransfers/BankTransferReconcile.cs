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
                    if (payload.Id > 0 && await notifications.RecordAsync(payload, JsonSerializer.Serialize(payload), ct, source.Name))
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

// SePay User API v2 (developer.sepay.vn/vi/sepay-api/v2/giao-dich/danh-sach): GET {ApiBaseUrl}/transactions?transfer_type=in&transaction_date_from=
// (giờ VN "yyyy-MM-dd HH:mm:ss")&per_page=100&page=n, header Authorization: Bearer <token>. Production https://userapi.sepay.vn/v2,
// sandbox https://userapi-sandbox.sepay.vn/v2 (token riêng từng môi trường). User-Agent trung thực = tên ứng dụng (Cloudflare của SePay chặn client không rõ).
public sealed class SePayTransactionSource(HttpClient http, IOptions<SePayOptions> options, ILogger<SePayTransactionSource> logger) : IBankTransactionSource
{
    private const int MaxPages = 5;
    private static readonly TimeZoneInfo Vietnam = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
    public string Name => SePayTransactionRules.ApiProvider;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ApiToken);

    public async Task<IReadOnlyList<SePayWebhookPayload>> RecentAsync(DateTime sinceUtc, CancellationToken ct = default)
    {
        var o = options.Value;
        // Cấu hình rỗng ("") = không lọc tài khoản (trước đây "" lọc bỏ mọi giao dịch có số tài khoản)
        var account = string.IsNullOrWhiteSpace(o.BankAccountNumber) ? null : o.BankAccountNumber.Trim();
        var since = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc), Vietnam).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var result = new List<SePayWebhookPayload>();
        // Mới nhất trước: vượt giới hạn trang thì bỏ giao dịch CŨ nhất (trước đây asc → bỏ đúng giao dịch mới mà người chờ tiền cần)
        for (var page = 1; page <= MaxPages; page++)
        {
            var url = $"{o.ApiBaseUrl.TrimEnd('/')}/transactions?transfer_type=in&per_page=100&page={page}&transaction_date_sort=desc" +
                      $"&transaction_date_from={Uri.EscapeDataString(since)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiToken);
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var body = await JsonSerializer.DeserializeAsync<SePayTransactionPage>(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            result.AddRange((body?.Data ?? []).Select(SePayTransactionRules.ToPayload).Where(x => x != null).Select(x => x!)
                .Where(x => account == null || x.AccountNumber == null || x.AccountNumber == account));
            if (body?.Meta?.Pagination?.HasMore != true)
                break;
            if (page == MaxPages)
                logger.LogWarning("Đối soát SePay: hơn {Max} giao dịch từ {Since} (giờ VN); chỉ lấy {Max} giao dịch mới nhất. Giảm SePay:Poll:LookbackMinutes.",
                    MaxPages * 100, since, MaxPages * 100);
        }
        // Ghi theo thứ tự thời gian (cũ → mới) như webhook
        result.Reverse();
        return result;
    }
}

public sealed class SePayTransactionPage
{
    [JsonPropertyName("data")] public List<SePayApiTransaction>? Data { get; set; }
    [JsonPropertyName("meta")] public SePayPageMeta? Meta { get; set; }
}

public sealed class SePayPageMeta
{
    [JsonPropertyName("pagination")] public SePayPagination? Pagination { get; set; }
}

public sealed class SePayPagination
{
    [JsonPropertyName("has_more")] public bool HasMore { get; set; }
}

public sealed class SePayApiTransaction
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("bank_brand_name")] public string? BankBrandName { get; set; }
    [JsonPropertyName("account_number")] public string? AccountNumber { get; set; }
    [JsonPropertyName("va")] public string? Va { get; set; }
    [JsonPropertyName("transaction_date")] public string? TransactionDate { get; set; }
    [JsonPropertyName("transfer_type")] public string? TransferType { get; set; }
    [JsonPropertyName("amount_in")] public decimal AmountIn { get; set; }
    [JsonPropertyName("amount_out")] public decimal AmountOut { get; set; }
    [JsonPropertyName("accumulated")] public decimal Accumulated { get; set; }
    [JsonPropertyName("transaction_content")] public string? Content { get; set; }
    [JsonPropertyName("reference_number")] public string? ReferenceNumber { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
}

public static class SePayTransactionRules
{
    // Bản ghi từ API mang nhà cung cấp riêng: id API v2 là UUID, id webhook là số → không cùng khóa (trùng lặp chặn bằng khóa tự nhiên)
    public const string ApiProvider = "SEPAY-API";

    // Id UUID → số 63-bit ổn định (khóa unique (nhà cung cấp, id) chống ghi lại cùng giao dịch API). Id rỗng → bỏ qua
    public static long StableId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return 0;
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id.Trim().ToLowerInvariant()));
        return (long)(BitConverter.ToUInt64(hash, 0) & long.MaxValue) is var v && v > 0 ? v : 1;
    }

    public static SePayWebhookPayload? ToPayload(SePayApiTransaction x)
    {
        var id = StableId(x.Id);
        if (id == 0)
            return null;
        var incoming = string.Equals(x.TransferType, "in", StringComparison.OrdinalIgnoreCase) || (x.TransferType == null && x.AmountIn > 0);
        return new SePayWebhookPayload
        {
            Id = id, Gateway = x.BankBrandName, TransactionDate = x.TransactionDate, AccountNumber = x.AccountNumber, SubAccount = x.Va,
            Code = x.Code, Content = x.Content, TransferType = incoming ? "in" : "out", TransferAmount = incoming ? x.AmountIn : x.AmountOut,
            Accumulated = x.Accumulated, ReferenceCode = x.ReferenceNumber, Description = "SePay API v2 (đối soát chủ động)"
        };
    }

    // Chuyển khoản tay: mã giao dịch thu ngân nhập khớp mã tham chiếu ngân hàng hoặc nằm trong nội dung chuyển khoản (≥ 6 ký tự)
    public static bool ReferenceMatches(string reference, string? referenceCode, string? content) =>
        string.Equals(referenceCode?.Trim(), reference, StringComparison.OrdinalIgnoreCase)
        || (reference.Length >= 6 && content != null && content.Contains(reference, StringComparison.OrdinalIgnoreCase));
}
