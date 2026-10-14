using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        builder.Property(x => x.FromCurrency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.ToCurrency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.Rate).HasPrecision(28, 10);
        builder.Property(x => x.Source).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(500);

        builder.HasIndex(x => new { x.FromCurrency, x.ToCurrency, x.EffectiveAt });
    }
}
