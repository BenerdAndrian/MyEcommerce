using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

[Table("PackagingSpecs")]
//spec kiện hàng dự tính (shop/admin phải tự tính thói quen đóng gói của riêng mình và dự toán đc kích thước và cân nặng của 1 sản phẩm số lượng 1 cái)
public class PackagingSpec : Entity
{
    //productId vs productVariantId chỉ 1 trong 2 tồn tại mà thôi
    public int? ProductId{set;get;}
    public virtual Product? Product{set;get;}
    public int? ProductVariantId{set;get;}
    public virtual ProductVariants? ProductVariant{set;get;}=null!;
    //spec cho quantity là 1
    public decimal Weight{set;get;} // Gram
    public decimal Width{set;get;} //cm
    public decimal Length{set;get;} //cm
    public decimal Height {set;get;}//cm
    public bool IsActive{set;get;}
    public int Quantity{set;get;}
    public string? ImageUrl{set;get;} 
    public string? PublicId{set;get;}
    public string? Description{set;get;}

    // s15r: chỉ trong bộ nhớ (AddOnPackagingRules.Resolve gán từ add-on Thay thế): hàng đóng hộp đi kiện riêng,
    // tối đa N cái mỗi kiện (ParcelSplitter). null = xếp chung như thường.
    [NotMapped]
    public int? MaxUnitsPerParcel{set;get;}
}