using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Mỗi after-sale chỉ có 1 shipment cho mỗi vai trò ở mỗi kho (tạo lặp/đồng thời → vi phạm unique)
public class AfterSaleShipmentIndexConfiguration : IEntityTypeConfiguration<OrderWarehouseShipment>
{
    public void Configure(EntityTypeBuilder<OrderWarehouseShipment> builder)
    {
        builder.HasIndex(x => new { x.AftersaleId, x.AfterSalePurpose, x.OrderWarehouseId })
            .IsUnique()
            .HasFilter("[AftersaleId] IS NOT NULL AND [AfterSalePurpose] IS NOT NULL");
    }
}

// Mỗi after-sale chỉ có 1 khoản thu cho mỗi mục đích
public class AfterSalePaymentIndexConfiguration : IEntityTypeConfiguration<es.Payment>
{
    public void Configure(EntityTypeBuilder<es.Payment> builder)
    {
        builder.HasOne<AfterSales>()
            .WithMany()
            .HasForeignKey(x => x.AfterSaleId)
            .OnDelete(DeleteBehavior.NoAction);

        // Một khoản thu mỗi (after-sale, mục đích) — trừ phần bù phí gửi hàng đổi (4): mỗi vận đơn một phần bù,
        // chống trùng bằng khóa unique của dòng AfterSaleChargeLines
        builder.HasIndex(x => new { x.AfterSaleId, x.Purpose })
            .IsUnique()
            .HasFilter("[AfterSaleId] IS NOT NULL AND [Purpose] <> 4");
    }
}
