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

    public ProductOptions ProductOptions { set; get; }

    [Required]
    [StringLength(100)]
    public string Value { set; get; } = null!;

    public ICollection<ProductVariantValue> ProductVariantValues { get; set; }
        = new List<ProductVariantValue>();
    // public ICollection<ProductOptions> ProductOptions{set;get;} = new List<ProductOptions>();
}