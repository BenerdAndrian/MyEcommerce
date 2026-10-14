using ef;
using Microsoft.EntityFrameworkCore;

public class ExchangeRateRepository
    : BaseRepository<ExchangeRate>, IExchangeRateRepository
{
    public ExchangeRateRepository(StoreDbContext context)
        : base(context)
    { }

    public async Task<ExchangeRate?> GetLatestAsync(
        string fromCurrency,
        string toCurrency,
        DateTime asOf,
        CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x =>
                x.FromCurrency == fromCurrency &&
                x.ToCurrency == toCurrency &&
                x.EffectiveAt <= asOf)
            .OrderByDescending(x => x.EffectiveAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<List<ExchangeRate>> GetHistoryAsync(
        string? fromCurrency,
        string? toCurrency,
        int take,
        CancellationToken cancellationToken = default)
    {
        var query = _dbSet.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(fromCurrency))
            query = query.Where(x => x.FromCurrency == fromCurrency);

        if (!string.IsNullOrWhiteSpace(toCurrency))
            query = query.Where(x => x.ToCurrency == toCurrency);

        return await query
            .OrderByDescending(x => x.EffectiveAt)
            .ThenByDescending(x => x.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }
}
