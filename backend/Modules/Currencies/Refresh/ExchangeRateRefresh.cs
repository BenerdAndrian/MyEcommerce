using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

// Cập nhật tỷ giá THAM KHẢO tự động (policy 13). Tỷ giá dùng để quy đổi rate vận chuyển quốc tế
// (EasyPost báo USD) sang tiền tệ order (VND) lúc checkout; checkout chỉ đọc bảng ExchangeRates
// (không gọi API ngoài mỗi lần), mỗi shipment snapshot tỷ giá đã dùng. Đây KHÔNG phải tỷ giá thanh toán
// của ngân hàng/VNPay: VNPay thu VND theo tổng order, không dùng tỷ giá này.
// Mặc định TẮT (Enabled = false): bật là quyết định vận hành vì gọi dịch vụ ngoài.
public class ExchangeRateRefreshOptions
{
    public const string SectionName = "ExchangeRates:Refresh";

    public bool Enabled { get; set; }

    // Nguồn cập nhật 1 lần/ngày; gọi thưa để không bị rate limit
    public int IntervalMinutes { get; set; } = 360;

    // "FROM/TO" (ISO 4217)
    public List<string> Pairs { get; set; } = ["USD/VND"];

    public int TimeoutSeconds { get; set; } = 15;
    public int MaxAttempts { get; set; } = 3;

    // Tỷ giá mới lệch quá % này so với dòng gần nhất bị từ chối (dữ liệu bất thường) → admin xem xét
    public decimal MaxChangePercent { get; set; } = 10m;

    public string BaseUrl { get; set; } = "https://open.er-api.com/v6/";
}

public sealed record FetchedExchangeRate(string FromCurrency, string ToCurrency, decimal Rate, DateTime EffectiveAt);

public interface IExchangeRateProvider
{
    // Ghi vào ExchangeRate.Source (nguồn + điều khoản)
    string Source { get; }

    Task<FetchedExchangeRate> FetchAsync(string fromCurrency, string toCurrency, CancellationToken cancellationToken);
}

// ExchangeRate-API "open access" (https://www.exchangerate-api.com/docs/free, đọc 2026-10-14):
// GET https://open.er-api.com/v6/latest/{BASE}, không cần key, cập nhật 1 lần/ngày, có rate limit
// (429), cho phép cache, KHÔNG được phân phối lại, yêu cầu ghi nguồn "Rates By Exchange Rate API".
public class OpenErApiExchangeRateProvider : IExchangeRateProvider
{
    private readonly HttpClient _httpClient;

    public OpenErApiExchangeRateProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Source => "Rates By Exchange Rate API (open.er-api.com, reference rate)";

    public async Task<FetchedExchangeRate> FetchAsync(string fromCurrency, string toCurrency, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync("latest/" + Uri.EscapeDataString(fromCurrency), cancellationToken);
        response.EnsureSuccessStatusCode();

        var body = await JsonSerializer.DeserializeAsync<OpenErApiResponse>(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Response tỷ giá rỗng.");

        if (body.Result != "success" ||
            !string.Equals(body.BaseCode, fromCurrency, StringComparison.OrdinalIgnoreCase) ||
            body.Rates == null ||
            !body.Rates.TryGetValue(toCurrency, out var rate))
        {
            throw new InvalidOperationException($"Response tỷ giá không hợp lệ ({body.Result}).");
        }

        return new FetchedExchangeRate(
            fromCurrency,
            toCurrency,
            rate,
            DateTimeOffset.FromUnixTimeSeconds(body.TimeLastUpdateUnix).UtcDateTime);
    }

    private sealed class OpenErApiResponse
    {
        [JsonPropertyName("result")] public string? Result { get; set; }
        [JsonPropertyName("base_code")] public string? BaseCode { get; set; }
        [JsonPropertyName("time_last_update_unix")] public long TimeLastUpdateUnix { get; set; }
        [JsonPropertyName("rates")] public Dictionary<string, decimal>? Rates { get; set; }
    }
}

public sealed record ExchangeRateRefreshResult(string Pair, string Outcome);

public interface IExchangeRateRefreshService
{
    Task<List<ExchangeRateRefreshResult>> RefreshAsync(CancellationToken cancellationToken);
}

public class ExchangeRateRefreshService : IExchangeRateRefreshService
{
    private readonly IExchangeRateProvider _provider;
    private readonly IExchangeRateRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ExchangeRateRefreshOptions _options;
    private readonly ExchangeRateOptions _rateOptions;
    private readonly ILogger<ExchangeRateRefreshService> _logger;

    public ExchangeRateRefreshService(
        IExchangeRateProvider provider,
        IExchangeRateRepository repository,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IOptions<ExchangeRateRefreshOptions> options,
        IOptions<ExchangeRateOptions> rateOptions,
        ILogger<ExchangeRateRefreshService> logger)
    {
        _provider = provider;
        _repository = repository;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _options = options.Value;
        _rateOptions = rateOptions.Value;
        _logger = logger;
    }

    // Từng cặp độc lập: lỗi cặp này không chặn cặp khác. Không bao giờ ghi đè/sửa dòng cũ (append-only).
    public async Task<List<ExchangeRateRefreshResult>> RefreshAsync(CancellationToken cancellationToken)
    {
        var results = new List<ExchangeRateRefreshResult>();

        foreach (var pair in _options.Pairs)
        {
            var parts = pair.Split('/', StringSplitOptions.TrimEntries);
            var from = parts.Length == 2 ? CurrencyPrecision.Normalize(parts[0]) : string.Empty;
            var to = parts.Length == 2 ? CurrencyPrecision.Normalize(parts[1]) : string.Empty;

            if (from.Length != 3 || to.Length != 3 || from == to)
            {
                results.Add(new(pair, "invalid-pair"));
                continue;
            }

            results.Add(new(pair, await RefreshPairAsync(from, to, cancellationToken)));
        }

        return results;
    }

    private async Task<string> RefreshPairAsync(string from, string to, CancellationToken cancellationToken)
    {
        FetchedExchangeRate? fetched = null;

        for (var attempt = 1; attempt <= Math.Max(1, _options.MaxAttempts) && fetched == null; attempt++)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 1, 120)));
                fetched = await _provider.FetchAsync(from, to, timeout.Token);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException
                                       && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Lấy tỷ giá {From}/{To} lần {Attempt} thất bại ({Error}).", from, to, attempt, ex.GetType().Name);

                if (attempt < _options.MaxAttempts)
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 2 * attempt)), _timeProvider, cancellationToken);
            }
        }

        if (fetched == null)
            return "provider-error";

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (fetched.Rate <= 0 || fetched.EffectiveAt > now.AddMinutes(5))
            return "invalid-response";

        // Quá cũ thì CurrencyConverter cũng sẽ từ chối: không ghi để không tạo cảm giác đã cập nhật
        if (fetched.EffectiveAt < now.AddHours(-_rateOptions.MaxAgeHours))
            return "stale";

        var latest = (await _repository.GetHistoryAsync(from, to, 1, cancellationToken)).FirstOrDefault();

        if (latest != null && latest.Source == _provider.Source && latest.EffectiveAt == fetched.EffectiveAt)
            return "unchanged";

        if (latest != null && latest.Rate > 0)
        {
            var changePercent = Math.Abs(fetched.Rate - latest.Rate) / latest.Rate * 100m;

            if (changePercent > _options.MaxChangePercent)
            {
                _logger.LogWarning(
                    "Tỷ giá {From}/{To} mới lệch {Change:0.##}% so với dòng gần nhất: không ghi, cần admin xem xét.",
                    from, to, changePercent);
                return "rejected-spike";
            }
        }

        await _repository.AddAsync(new ExchangeRate
        {
            FromCurrency = from,
            ToCurrency = to,
            Rate = fetched.Rate,
            Source = _provider.Source,
            EffectiveAt = fetched.EffectiveAt,
            CreatedAt = now,
            Note = "Auto refresh (reference rate, not a bank/payment rate)"
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return "added";
    }
}

public class ExchangeRateRefreshWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ExchangeRateRefreshOptions _options;
    private readonly ILogger<ExchangeRateRefreshWorker> _logger;

    public ExchangeRateRefreshWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<ExchangeRateRefreshOptions> options,
        ILogger<ExchangeRateRefreshWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(30, _options.IntervalMinutes)));

        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var results = await scope.ServiceProvider
                    .GetRequiredService<IExchangeRateRefreshService>()
                    .RefreshAsync(stoppingToken);

                _logger.LogInformation("Cập nhật tỷ giá: {Results}", string.Join(", ", results.Select(x => $"{x.Pair}={x.Outcome}")));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi cập nhật tỷ giá.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
