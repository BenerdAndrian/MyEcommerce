using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class AfterSalesConfiguration : IEntityTypeConfiguration<AfterSales>
{
    public void Configure(EntityTypeBuilder<AfterSales> builder)
    {
        // 2 snapshot địa chỉ (lấy hàng / giao lại) cùng kiểu, không có khóa riêng:
        // owned type, mỗi snapshot 1 bảng, khóa = AfterSaleId.
        // Trước đây EF không xác định được quan hệ -> model không build được.
        builder.OwnsOne(x => x.AfterSalePickUpAddressSnapshot, snapshot =>
        {
            snapshot.ToTable("AfterSalePickupAddressSnapshots");
            snapshot.WithOwner(x => x.AfterSale).HasForeignKey(x => x.AfterSaleId);
            snapshot.HasKey(x => x.AfterSaleId);
        });

        builder.OwnsOne(x => x.AfterSaleDeliveryAddressSnapshot, snapshot =>
        {
            snapshot.ToTable("AfterSaleDeliveryAddressSnapshots");
            snapshot.WithOwner(x => x.AfterSale).HasForeignKey(x => x.AfterSaleId);
            snapshot.HasKey(x => x.AfterSaleId);
        });

        builder.HasOne(x => x.Item)
            .WithOne(x => x.AfterSales)
            .HasForeignKey<AfterSalesItem>(x => x.AfterSalesId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ExchangeItem)
            .WithOne(x => x.AfterSales)
            .HasForeignKey<AfterSalesExchangeItem>(x => x.AfterSalesId)
            .OnDelete(DeleteBehavior.Cascade);

        // Kho nhận hàng trả = OptedWarehouseId. Trước đây navigation dùng FK bóng "WarehouseId"
        // nên OptedWarehouseId không phải FK và Warehouse luôn null.
        builder.HasOne(x => x.Warehouse)
            .WithMany()
            .HasForeignKey(x => x.OptedWarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.ReturnShippingQuote).HasPrecision(18, 2);
        builder.Property(x => x.ReturnShippingDifferenceAmount).HasPrecision(18, 2);
        builder.Property(x => x.ReplacementShippingAmount).HasPrecision(18, 2);
        builder.Property(x => x.ExchangeChargeAmount).HasPrecision(18, 2);
        builder.Property(x => x.SelfShipCarrier).HasMaxLength(100);
        builder.Property(x => x.SelfShipTrackingCode).HasMaxLength(100);
    }
}

public class AfterSalesItemConfiguration : IEntityTypeConfiguration<AfterSalesItem>
{
    public void Configure(EntityTypeBuilder<AfterSalesItem> builder)
    {
        // FK là ProductVariantId. Trước đây EF tạo FK bóng bắt buộc "ProductVariantsId" (luôn 0)
        // nên mọi yêu cầu trả hàng lỗi FOREIGN KEY khi lưu.
        builder.HasOne(x => x.ProductVariants)
            .WithMany()
            .HasForeignKey(x => x.ProductVariantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
