public class ExchangeRateService : IExchangeRateService
{
    private const int MaxHistory = 200;

    private readonly IExchangeRateRepository _exchangeRateRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly IUserNameLookup _userNames;

    public ExchangeRateService(
        IExchangeRateRepository exchangeRateRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IUserNameLookup userNames)
    {
        _userNames = userNames;
        _exchangeRateRepository = exchangeRateRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    // Tỷ giá không sửa/xóa: nhập dòng mới để thay thế, lịch sử giữ nguyên cho audit
    public async Task<ExchangeRateDto> CreateAsync(
        CreateExchangeRateDto dto,
        CancellationToken cancellationToken = default)
    {
        var from = CurrencyPrecision.Normalize(dto.FromCurrency);
        var to = CurrencyPrecision.Normalize(dto.ToCurrency);

        if (from.Length != 3 || to.Length != 3 ||
            !from.All(char.IsAsciiLetter) || !to.All(char.IsAsciiLetter))
        {
            throw new BadRequestException("Mã tiền tệ phải gồm 3 chữ cái (ISO 4217).");
        }

        if (from == to)
            throw new BadRequestException("Hai tiền tệ của tỷ giá phải khác nhau.");

        if (dto.Rate <= 0)
            throw new BadRequestException("Tỷ giá phải lớn hơn 0.");

        if (string.IsNullOrWhiteSpace(dto.Source))
            throw new BadRequestException("Phải ghi rõ nguồn tỷ giá.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var entity = new ExchangeRate
        {
            FromCurrency = from,
            ToCurrency = to,
            Rate = dto.Rate,
            Source = dto.Source.Trim(),
            EffectiveAt = dto.EffectiveAt?.ToUniversalTime() ?? now,
            CreatedAt = now,
            CreatedByUserId = _currentUserService.UserId,
            Note = dto.Note
        };

        await _exchangeRateRepository.AddAsync(entity);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var names = await _userNames.GetNamesAsync([entity.CreatedByUserId], cancellationToken);
        return ToDto(entity, names);
    }

    public async Task<List<ExchangeRateDto>> GetHistoryAsync(
        string? fromCurrency,
        string? toCurrency,
        int take,
        CancellationToken cancellationToken = default)
    {
        var rates = await _exchangeRateRepository.GetHistoryAsync(
            string.IsNullOrWhiteSpace(fromCurrency) ? null : CurrencyPrecision.Normalize(fromCurrency),
            string.IsNullOrWhiteSpace(toCurrency) ? null : CurrencyPrecision.Normalize(toCurrency),
            Math.Clamp(take, 1, MaxHistory),
            cancellationToken);

        var names = await _userNames.GetNamesAsync(rates.Select(x => x.CreatedByUserId), cancellationToken);
        return rates.Select(x => ToDto(x, names)).ToList();
    }

    private static ExchangeRateDto ToDto(ExchangeRate x, IReadOnlyDictionary<int, string> names)
    {
        return new ExchangeRateDto
        {
            Id = x.Id,
            FromCurrency = x.FromCurrency,
            ToCurrency = x.ToCurrency,
            Rate = x.Rate,
            Source = x.Source,
            EffectiveAt = x.EffectiveAt,
            CreatedAt = x.CreatedAt,
            CreatedByUserId = x.CreatedByUserId,
            CreatedByUserName = names.NameOf(x.CreatedByUserId),
            Note = x.Note
        };
    }
}
