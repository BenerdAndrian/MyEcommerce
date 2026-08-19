using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;

[Table("ProductVariantValues")]
public class ProductVariantValue
{
    [Key]
    public int ProductVariantValueId { set; get; }

    public int ProductVariantID { set; get; }

    public virtual ProductVariants ProductVariant { set; get; } = null!;

    public int OptionValueID { set; get; }

    [ForeignKey(nameof(OptionValueID))]
    public virtual OptionValue OptionValue { get; set; } = null!;

}