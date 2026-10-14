using Microsoft.Extensions.Options;

// Quy đổi tiền theo bảng tỷ giá admin nhập. Không có tỷ giá hợp lệ (chưa nhập, chưa hiệu lực,
// quá hạn) -> null, không bao giờ tự đoán tỷ giá. Cache theo scope (1 request) để một lần
// checkout chỉ đọc mỗi cặp tiền tệ một lần và mọi rate dùng cùng một tỷ giá.
public class CurrencyConverter : ICurrencyConverter
{
    private readonly IExchangeRateRepository _exchangeRateRepository;
    private readonly TimeProvider _timeProvider;
    private readonly ExchangeRateOptions _exchangeRateOptions;
    private readonly Dictionary<(string From, string To), ExchangeRate?> _cache = [];

    public CurrencyConverter(
        IExchangeRateRepository exchangeRateRepository,
        TimeProvider timeProvider,
        IOptions<StoreCurrencyOptions> storeOptions,
        IOptions<ExchangeRateOptions> exchangeRateOptions)
    {
        _exchangeRateRepository = exchangeRateRepository;
        _timeProvider = timeProvider;
        _exchangeRateOptions = exchangeRateOptions.Value;
        BaseCurrency = CurrencyPrecision.Normalize(storeOptions.Value.BaseCurrency);
    }

    public string BaseCurrency { get; }

    public async Task<CurrencyConversion?> TryConvertAsync(
        decimal amount,
        string fromCurrency,
        string toCurrency,
        CancellationToken cancellationToken = default)
    {
        var from = CurrencyPrecision.Normalize(fromCurrency);
        var to = CurrencyPrecision.Normalize(toCurrency);

        if (from.Length != 3 || to.Length != 3)
            return null;

        if (from == to)
        {
            return new CurrencyConversion(
                amount,
                from,
                CurrencyPrecision.Round(amount, to),
                to,
                1m,
                "identity",
                null,
                null);
        }

        var exchangeRate = await GetValidRateAsync(from, to, cancellationToken);

        if (exchangeRate == null)
            return null;

        return new CurrencyConversion(
            amount,
            from,
            CurrencyPrecision.Round(amount * exchangeRate.Rate, to),
            to,
            exchangeRate.Rate,
            exchangeRate.Source,
            exchangeRate.EffectiveAt,
            exchangeRate.Id);
    }

    private async Task<ExchangeRate?> GetValidRateAsync(
        string from,
        string to,
        CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue((from, to), out var cached))
            return cached;

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var rate = await _exchangeRateRepository.GetLatestAsync(
            from,
            to,
            now,
            cancellationToken);

        if (rate != null &&
            (rate.Rate <= 0 ||
             rate.EffectiveAt < now.AddHours(-_exchangeRateOptions.MaxAgeHours)))
        {
            rate = null;
        }

        _cache[(from, to)] = rate;

        return rate;
    }
}
