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
    }
}
