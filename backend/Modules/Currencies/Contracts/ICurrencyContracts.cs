public interface IExchangeRateRepository : IBaseRepository<ExchangeRate>
{
    // Tỷ giá mới nhất có hiệu lực tại thời điểm asOf
    Task<ExchangeRate?> GetLatestAsync(
        string fromCurrency,
        string toCurrency,
        DateTime asOf,
        CancellationToken cancellationToken = default);

    Task<List<ExchangeRate>> GetHistoryAsync(
        string? fromCurrency,
        string? toCurrency,
        int take,
        CancellationToken cancellationToken = default);
}

public interface ICurrencyConverter
{
    string BaseCurrency { get; }

    // null = không có tỷ giá hợp lệ: caller phải coi số tiền là không dùng được
    Task<CurrencyConversion?> TryConvertAsync(
        decimal amount,
        string fromCurrency,
        string toCurrency,
        CancellationToken cancellationToken = default);
}

public interface IExchangeRateService
{
    Task<ExchangeRateDto> CreateAsync(
        CreateExchangeRateDto dto,
        CancellationToken cancellationToken = default);

    Task<List<ExchangeRateDto>> GetHistoryAsync(
        string? fromCurrency,
        string? toCurrency,
        int take,
        CancellationToken cancellationToken = default);
}
