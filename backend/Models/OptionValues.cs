using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

[Table("OptionVariants")]
public class OptionValue
{
    [Key]
    public int OptionValueID { set; get; }

    [Required]
    public int ProductOptionID { set; get; }
    [ForeignKey(nameof(ProductOptionID))]
    public virtual ProductOptions ProductOptions { set; get; } = null!;

    [Required]
    [StringLength(100)]
    public string Value { set; get; } = null!;

    public virtual ICollection<ProductVariantValue> ProductVariantValues { get; set; }
        = new List<ProductVariantValue>();
    // public ICollection<ProductOptions> ProductOptions{set;get;} = new List<ProductOptions>();
}