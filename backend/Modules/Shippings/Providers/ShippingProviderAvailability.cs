using ef;
using Microsoft.EntityFrameworkCore;

public sealed record RouteProvider(IShippingProvider Provider, string? ShopId);

public interface IShippingProviderAvailability
{
    // Provider một kho dùng được cho tuyến from → to: kho bật provider (WarehouseShippingProviders),
    // provider đang active trong danh mục, adapter tồn tại, đủ cấu hình và khai báo phục vụ tuyến.
    Task<List<RouteProvider>> GetProvidersForRouteAsync(int warehouseId, string? fromCountryCode, string? toCountryCode);

    // Provider đã dùng để mua label (đối soát/hủy): chỉ cần adapter + mã shop của kho
    Task<RouteProvider> GetProviderForWarehouseAsync(int warehouseId, string providerCode);
}

public class ShippingProviderAvailability : IShippingProviderAvailability
{
    private readonly StoreDbContext _db;
    private readonly IEnumerable<IShippingProvider> _providers;
    private readonly ILogger<ShippingProviderAvailability> _logger;

    public ShippingProviderAvailability(
        StoreDbContext db,
        IEnumerable<IShippingProvider> providers,
        ILogger<ShippingProviderAvailability> logger)
    {
        _db = db;
        _providers = providers;
        _logger = logger;
    }

    public async Task<List<RouteProvider>> GetProvidersForRouteAsync(
        int warehouseId,
        string? fromCountryCode,
        string? toCountryCode)
    {
        if (string.IsNullOrWhiteSpace(fromCountryCode) || string.IsNullOrWhiteSpace(toCountryCode))
            return [];

        var rows = await LoadEnabledAsync(warehouseId);
        var result = new List<RouteProvider>();

        foreach (var row in rows)
        {
            var adapter = FindAdapter(row.ShipmentProvider.ShipmentProviderCode);

            if (adapter == null)
            {
                _logger.LogWarning(
                    "Kho {WarehouseId} bật provider {Provider} nhưng chưa có adapter: bỏ qua.",
                    warehouseId,
                    row.ShipmentProvider.ShipmentProviderCode);
                continue;
            }

            if (!adapter.IsConfigured)
            {
                _logger.LogWarning(
                    "Provider {Provider} chưa đủ cấu hình (credentials): bỏ qua.",
                    adapter.ShippingCode);
                continue;
            }

            if (adapter.SupportsRoute(fromCountryCode, toCountryCode))
                result.Add(new RouteProvider(adapter, row.ExternalShopId));
        }

        return result;
    }

    public async Task<RouteProvider> GetProviderForWarehouseAsync(int warehouseId, string providerCode)
    {
        var adapter = FindAdapter(providerCode)
            ?? throw new BadRequestException($"Không có adapter cho nhà vận chuyển '{providerCode}'.");

        var row = await _db.Set<WarehouseShippingProvider>()
            .AsNoTracking()
            .Include(x => x.ShipmentProvider)
            .FirstOrDefaultAsync(x =>
                x.WarehouseId == warehouseId &&
                x.ShipmentProvider.ShipmentProviderCode == adapter.ShippingCode);

        return new RouteProvider(adapter, row?.ExternalShopId);
    }

    private async Task<List<WarehouseShippingProvider>> LoadEnabledAsync(int warehouseId) =>
        await _db.Set<WarehouseShippingProvider>()
            .AsNoTracking()
            .Include(x => x.ShipmentProvider)
            .Where(x =>
                x.WarehouseId == warehouseId &&
                x.IsEnabled &&
                x.ShipmentProvider.IsActive)
            .OrderBy(x => x.ShipmentProviderId)
            .ToListAsync();

    private IShippingProvider? FindAdapter(string code) =>
        _providers.FirstOrDefault(x => string.Equals(x.ShippingCode, code, StringComparison.OrdinalIgnoreCase));
}
