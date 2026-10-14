using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Phân công nhân viên kho (role "Warehouse") cho kho. Một user có thể phụ trách nhiều kho.
// Chỉ có tác dụng khi user mang role Warehouse; Admin luôn thấy mọi kho (IWarehouseScope).
public class UserWarehouse : Entity
{
    public int UserId { get; set; }
    public int WarehouseId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
}

public class UserWarehouseConfiguration : IEntityTypeConfiguration<UserWarehouse>
{
    public void Configure(EntityTypeBuilder<UserWarehouse> builder)
    {
        builder.ToTable("UserWarehouses");

        builder.HasIndex(x => new { x.UserId, x.WarehouseId }).IsUnique();
        builder.HasIndex(x => x.WarehouseId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
