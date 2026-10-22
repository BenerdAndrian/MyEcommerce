using Application.Common.Geocoding;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

// Phần dữ liệu demo của "DevSeed:Shipping" (chỉ Development, gọi từ DevelopmentShippingConfigSeeder):
//  - CatalogItems: SKU dev-only để kiểm thử đóng gói (nhỏ/nhiều số lượng, trung bình, nặng, cồng kềnh,
//    sát ngưỡng, vượt giới hạn carrier). Tạo Product + Variant + Stock + PackagingSpec khi SKU chưa có;
//    SKU đã có thì bỏ qua hoàn toàn (không sửa giá/tồn kho/spec admin đã chỉnh).
//  - WarehouseLocations / AddressWards: gắn tỉnh/phường mô hình 2 cấp (bảng Provinces/Wards) cho kho
//    và địa chỉ demo CHỈ khi đang trống (carrier nội địa như GHN cần phường/xã).
// Không có giá trị nào trong code; giá trị nằm ở appsettings.Development.json (DevSeed:Shipping).
public static class DevelopmentCatalogSeeder
{
    public static async Task SeedAsync(
        IServiceProvider services,
        DevSeedShippingOptions options,
        DevSeedShippingReport report,
        CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<StoreDbContext>();

        foreach (var location in options.WarehouseLocations)
        {
            var warehouse = await db.Set<Warehouse>().FirstOrDefaultAsync(x => x.Id == location.WarehouseId, cancellationToken);
            if (warehouse == null)
                continue;

            // SĐT liên hệ kho (người nhận hàng trả): chỉ điền khi trống, không đè dữ liệu admin
            if (string.IsNullOrWhiteSpace(warehouse.ContactPhone) && !string.IsNullOrWhiteSpace(location.ContactPhone))
            {
                warehouse.ContactPhone = location.ContactPhone;
                await db.SaveChangesAsync(cancellationToken);
                report.Locations++;
            }

            // Tọa độ kho (hỏa tốc cần khoảng cách kho → khách): chỉ điền khi trống, nguồn Manual (giá trị cấu hình,
            // lấy từ geocoding thật của địa chỉ kho dev); admin geocode lại qua PUT api/Warehouse thì đè giá trị này.
            if ((warehouse.Latitude == null || warehouse.Longitude == null) && location.Latitude != null && location.Longitude != null)
            {
                CoordinateValidator.Validate(location.Latitude, location.Longitude);
                warehouse.Latitude = location.Latitude;
                warehouse.Longitude = location.Longitude;
                warehouse.GeocodingSource = GeocodingSource.Manual;
                warehouse.GeocodedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                report.Locations++;
            }

            if (warehouse.ProvinceId != null && warehouse.WardId != null)
                continue;

            var (province, ward) = await FindLocationAsync(db, location.ProvinceName, location.WardName, cancellationToken);
            warehouse.ProvinceId ??= province.Id;
            warehouse.WardId ??= ward.Id;
            await db.SaveChangesAsync(cancellationToken);
            report.Locations++;
        }

        foreach (var location in options.AddressWards)
        {
            var address = await db.Set<UserAddress>().FirstOrDefaultAsync(x => x.Id == location.UserAddressId, cancellationToken);
            if (address == null || !string.IsNullOrWhiteSpace(address.WardName))
                continue;

            var (province, ward) = await FindLocationAsync(db, location.ProvinceName, location.WardName, cancellationToken);
            address.ProvinceName = province.FullName;
            address.WardName = ward.FullName;
            await db.SaveChangesAsync(cancellationToken);
            report.Locations++;
        }

        var packagingSpecService = services.GetRequiredService<IPackagingSpecService>();

        foreach (var item in options.CatalogItems)
        {
            if (string.IsNullOrWhiteSpace(item.Sku) || item.Price <= 0 || item.CategoryId <= 0)
                throw new InvalidOperationException($"{DevelopmentShippingConfigSeeder.SectionName}:CatalogItems: cần Sku, Price > 0, CategoryId.");

            if (await db.Set<ProductVariants>().AnyAsync(x => x.SKU == item.Sku, cancellationToken))
                continue;

            var product = new Product
            {
                ProductName = item.ProductName,
                Description = item.Description ?? $"Dev seed: {item.ProductName}",
                CategoryID = item.CategoryId,
                IsActive = true
            };

            var variant = new ProductVariants
            {
                Product = product,
                SKU = item.Sku,
                Price = item.Price,
                IsActive = true,
                IsRequiredSeparateParcel = item.IsRequiredSeparateParcel
            };

            db.Add(product);
            db.Add(variant);

            foreach (var stock in item.Stocks)
            {
                db.Add(new Stock
                {
                    ProductVariants = variant,
                    WarehouseID = stock.WarehouseId,
                    OnHand = stock.OnHand,
                    ReservedQuantity = 0
                });
            }

            await db.SaveChangesAsync(cancellationToken);

            if (item.PackagingSpec != null)
            {
                await packagingSpecService.CreateProductVariantPackagingSpec(
                    variant.Id,
                    new CreatePackagingSpecDto
                    {
                        Weight = item.PackagingSpec.Weight,
                        Length = item.PackagingSpec.Length,
                        Width = item.PackagingSpec.Width,
                        Height = item.PackagingSpec.Height,
                        Description = "Development seed (packed unit)"
                    });
                report.PackagingSpecs++;
            }

            report.CatalogItems++;
        }
    }

    private static async Task<(Province Province, Ward Ward)> FindLocationAsync(
        StoreDbContext db,
        string provinceName,
        string wardName,
        CancellationToken cancellationToken)
    {
        var province = await db.Set<Province>()
            .FirstOrDefaultAsync(x => x.FullName == provinceName, cancellationToken)
            ?? throw new InvalidOperationException($"DevSeed: không có tỉnh/thành '{provinceName}' (VietnamLocationSeeder chưa chạy?).");

        var ward = await db.Set<Ward>()
            .FirstOrDefaultAsync(x => x.ProvinceId == province.Id && x.FullName == wardName, cancellationToken)
            ?? throw new InvalidOperationException($"DevSeed: không có phường/xã '{wardName}' thuộc '{provinceName}'.");

        return (province, ward);
    }
}

public class DevSeedCatalogItem
{
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int CategoryId { get; set; }
    public decimal Price { get; set; }
    public bool IsRequiredSeparateParcel { get; set; }
    public List<DevSeedStock> Stocks { get; set; } = [];
    // Kích thước/khối lượng 1 đơn vị ĐÃ ĐÓNG GÓI (hộp giao hàng), không phải kích thước sản phẩm trần
    public DevSeedPackagingSpec? PackagingSpec { get; set; }
}

public class DevSeedStock
{
    public int WarehouseId { get; set; }
    public int OnHand { get; set; }
}

public class DevSeedLocation
{
    public int WarehouseId { get; set; }
    public int UserAddressId { get; set; }
    public string ProvinceName { get; set; } = string.Empty;
    public string WardName { get; set; } = string.Empty;
    // Chỉ cho kho: SĐT liên hệ (ví dụ Development)
    public string? ContactPhone { get; set; }
    // Chỉ cho kho: tọa độ (điền khi kho chưa có)
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}
