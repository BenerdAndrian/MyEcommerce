using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class ParcelConfiguration
    : IEntityTypeConfiguration<Parcel>
{
    public void Configure(EntityTypeBuilder<Parcel> builder)
    {
        builder.ToTable("Parcels");

        builder.HasKey(x => x.Id);

        builder.HasOne(x => x.OrderWarehouseShipment)
            .WithMany(x => x.Parcels)
            .HasForeignKey(x => x.OrderWarehouseShipmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.ParcelWidth)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.ParcelLength)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.ParcelHeight)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.ParcelWeight)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.HasIndex(x => x.OrderWarehouseShipmentId);
    }
}