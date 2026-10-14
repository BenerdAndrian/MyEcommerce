using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Provider vận chuyển (tích hợp) mà một kho được phép dùng (policy 12). Tách biệt:
//  - ShipmentProvider: danh mục tích hợp (mã adapter, bật/tắt toàn hệ thống)
//  - IShippingProvider: adapter (credentials, khả năng tuyến)
//  - WarehouseShippingProvider: kho nào bật provider nào + mã shop/điểm lấy hàng của kho ở provider
//  - WarehouseShippingMethod: kho nào phục vụ method nào (Economy/Fastest/Superfast)
// Chưa có dòng / IsEnabled = false → kho không dùng provider đó (không suy ra từ danh mục).
// ExternalShopId không phải secret (token nằm ở user-secrets/secret manager); null = shop mặc định
// cấu hình cho provider (vd. GHN:ShopId).
public class WarehouseShippingProvider : Entity
{
    public int WarehouseId { get; set; }
    public virtual Warehouse Warehouse { get; set; } = null!;

    public int ShipmentProviderId { get; set; }
    public virtual ShipmentProvider ShipmentProvider { get; set; } = null!;

    public bool IsEnabled { get; set; }

    public string? ExternalShopId { get; set; }

    public DateTime UpdatedAt { get; set; }
    public int? UpdatedByUserId { get; set; }
}

public class WarehouseShippingProviderConfiguration :
    IEntityTypeConfiguration<WarehouseShippingProvider>,
    IEntityTypeConfiguration<WarehouseShippingMethod>
{
    public void Configure(EntityTypeBuilder<WarehouseShippingProvider> builder)
    {
        builder.ToTable("WarehouseShippingProviders");
        builder.Property(x => x.ExternalShopId).HasMaxLength(50);
        builder.HasIndex(x => new { x.WarehouseId, x.ShipmentProviderId }).IsUnique();

        builder.HasOne(x => x.Warehouse)
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ShipmentProvider)
            .WithMany()
            .HasForeignKey(x => x.ShipmentProviderId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    // Một kho chỉ có 1 dòng cho mỗi method (service upsert; trước đây không có ràng buộc DB)
    public void Configure(EntityTypeBuilder<WarehouseShippingMethod> builder)
    {
        builder.HasIndex(x => new { x.WarehouseId, x.ShippingMethodId }).IsUnique();
    }
}
