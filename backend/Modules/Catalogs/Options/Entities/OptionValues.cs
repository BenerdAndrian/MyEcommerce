using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

[Table("OptionVariants")]
public class OptionValue : Entity
{
   

    [Required]
    public int ProductOptionID { set; get; }
    [ForeignKey(nameof(ProductOptionID))]
    public virtual ProductOptions ProductOptions { set; get; } = null!;

    [Required]
    [StringLength(100)]
    public string Value { set; get; } = null!;

    // Thứ tự hiển thị (S, M, L…), s15e O1; tạo mới = cuối danh sách
    public int SortOrder { set; get; }

    // O2: giá trị mẫu đã sao chép (lọc chung "Màu = Đen" trên nhiều sản phẩm); null = giá trị tự gõ
    public int? OptionTemplateValueId { set; get; }

    public virtual ICollection<ProductVariantValue> ProductVariantValues { get; set; }
        = new List<ProductVariantValue>();
    // public ICollection<ProductOptions> ProductOptions{set;get;} = new List<ProductOptions>();
}