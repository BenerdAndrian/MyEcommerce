using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

[Table("ProductOptions")]
public class ProductOptions : Entity
{
   
    
    [Required]
    public int ProductID{set;get;}
    
    [Required]
    public virtual Product Product{set;get;} = null!; 

    [StringLength(50)]
    public string OptionName{set;get;} = null!;

    // Thứ tự hiển thị (Màu trước Size…), s15e O1; tạo mới = cuối danh sách
    public int SortOrder{set;get;}

    // O2: mẫu đã sao chép (null = option tự gõ)
    public int? OptionTemplateId{set;get;}

    public virtual ICollection<OptionValue> OptionValues{set;get;}
    = new List<OptionValue>();
}