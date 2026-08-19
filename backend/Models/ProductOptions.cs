using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

[Table("ProductOptions")]
public class ProductOptions
{
    [Key]
    public int ProductOptionID{set;get;}
    
    [Required]
    public int ProductID{set;get;}
    
    [Required]
    public virtual Product Product{set;get;} = null!; 

    [StringLength(50)]
    public string OptionName{set;get;} = null!;

    public virtual ICollection<OptionValue> OptionValues{set;get;}
    = new List<OptionValue>();
}