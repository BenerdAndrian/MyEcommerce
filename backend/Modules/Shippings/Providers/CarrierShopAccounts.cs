using ef;
using Microsoft.EntityFrameworkCore;

// Tài khoản shop của từng kho ở nhà vận chuyển (WarehouseShippingProviders.ExternalShopId). Một chỗ cho mọi hãng:
// adapter gọi API bằng shop của kho, nguồn tracking / COD hỏi đúng shop, webhook chỉ nhận đơn của shop thuộc hệ thống.
public interface ICarrierShopAccounts
{
    // Mã shop của kho ở hãng; null = kho dùng shop mặc định trong cấu hình của hãng
    Task<string?> ShopIdForWarehouseAsync(string providerCode, int warehouseId, CancellationToken cancellationToken = default);

    // Mã shop có phải của một kho trong hệ thống không (shop mặc định do adapter tự so)
    Task<bool> IsWarehouseShopAsync(string providerCode, string shopId, CancellationToken cancellationToken = default);
}

public sealed class CarrierShopAccounts(StoreDbContext db) : ICarrierShopAccounts
{
    public Task<string?> ShopIdForWarehouseAsync(string providerCode, int warehouseId, CancellationToken cancellationToken = default) =>
        db.Set<WarehouseShippingProvider>()
            .AsNoTracking()
            .Where(x => x.WarehouseId == warehouseId && x.ShipmentProvider.ShipmentProviderCode == providerCode)
            .Select(x => x.ExternalShopId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> IsWarehouseShopAsync(string providerCode, string shopId, CancellationToken cancellationToken = default) =>
        db.Set<WarehouseShippingProvider>()
            .AnyAsync(x => x.ShipmentProvider.ShipmentProviderCode == providerCode && x.ExternalShopId == shopId, cancellationToken);
}

// Lô hàng / báo giá tạo trước khi lưu mã hãng (lúc đó chỉ có EasyPost): một chỗ quyết định mã hãng khi thiếu
public static class LegacyShippingProvider
{
    public const string Code = "EasyPost";

    public static string Resolve(string? providerCode) => providerCode ?? Code;
}
