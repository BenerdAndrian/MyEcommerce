using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;

[Table("ProductVariantValues")]
public class ProductVariantValue
{
    public int ProductVariantID { set; get; }

    public ProductVariants ProductVariant { set; get; } = null!;

    public int OptionValueID { set; get; }

    [NotNull]
    public OptionValue OptionValue { set; get; } = null!;
}