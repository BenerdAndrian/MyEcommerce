using es;

namespace backend.Tests.Fakes;

public sealed class FixedTimeProvider : TimeProvider
{
    public FixedTimeProvider(DateTime utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTime UtcNow { get; set; }

    public override DateTimeOffset GetUtcNow() => new(UtcNow, TimeSpan.Zero);
}

// Repository giả lưu trong bộ nhớ, đủ cho các service chỉ đọc
public class InMemoryRepository<T> : IBaseRepository<T> where T : class
{
    public List<T> Items { get; } = [];

    public Task<List<T>> GetAllAsync(Func<IQueryable<T>, IQueryable<T>>? queryModifier = null)
    {
        var query = Items.AsQueryable();
        return Task.FromResult((queryModifier?.Invoke(query) ?? query).ToList());
    }

    public Task<T?> GetByIdAsync(int id, Func<IQueryable<T>, IQueryable<T>>? include = null)
    {
        return Task.FromResult(Items.FirstOrDefault(x => ((Entity)(object)x).Id == id));
    }

    public Task UpdateAsync(T entity) => Task.CompletedTask;

    public Task<T> AddAsync(T entity)
    {
        Items.Add(entity);
        return Task.FromResult(entity);
    }

    public void Delete(T entity) => Items.Remove(entity);

    public Task DeleteByIdAsync(int id)
    {
        Items.RemoveAll(x => ((Entity)(object)x).Id == id);
        return Task.CompletedTask;
    }
}

public sealed class FakeShipmentMethodRepository
    : InMemoryRepository<ShippingMethod>, IShipmentMethodRepository
{
    public FakeShipmentMethodRepository()
    {
        Items.Add(new ShippingMethod { Id = 1, Name = "Economy", Description = "", ShipmentMethodType = ShippingMethodType.Economy, IsActive = true, IsDefault = true });
        Items.Add(new ShippingMethod { Id = 2, Name = "Fastest", Description = "", ShipmentMethodType = ShippingMethodType.Fastest, IsActive = true });
    }

    public Task<ShippingMethod?> GetSuperFastMethod() => Task.FromResult<ShippingMethod?>(null);

    public Task<List<ShippingMethod>> GetForCheckoutReconcileAsync(List<int> shippingMethodIds)
        => Task.FromResult(Items.Where(x => shippingMethodIds.Contains(x.Id)).ToList());
}

public sealed class FakeExchangeRateRepository
    : InMemoryRepository<ExchangeRate>, IExchangeRateRepository
{
    public int Lookups { get; private set; }

    public Task<ExchangeRate?> GetLatestAsync(
        string fromCurrency,
        string toCurrency,
        DateTime asOf,
        CancellationToken cancellationToken = default)
    {
        Lookups++;

        return Task.FromResult(Items
            .Where(x => x.FromCurrency == fromCurrency && x.ToCurrency == toCurrency && x.EffectiveAt <= asOf)
            .OrderByDescending(x => x.EffectiveAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault());
    }

    public Task<List<ExchangeRate>> GetHistoryAsync(
        string? fromCurrency,
        string? toCurrency,
        int take,
        CancellationToken cancellationToken = default)
        => Task.FromResult(Items.Take(take).ToList());
}
