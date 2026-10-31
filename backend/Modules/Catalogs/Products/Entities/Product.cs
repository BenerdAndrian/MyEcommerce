using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;
using Microsoft.EntityFrameworkCore;

namespace ef
{
    [Table("Product")]
    public class Product : Entity
    {


        [Required]
        [StringLength(100)]
        public string ProductName { get; set; } = string.Empty;

        [StringLength(200)]
        public string Description { get; set; } = string.Empty;
        public int CategoryID { get; set; }
        // E4: nhóm thuế riêng của sản phẩm (null = theo danh mục / mặc định; TaxRateRules)
        public int? TaxCategoryId { get; set; }
        [Required]
        [ForeignKey(nameof(CategoryID))]
        public virtual Category Category { get; set; } = null!;
        public int? BrandId { set; get; }
        public virtual Brand? Brand { set; get; }
        public bool IsActive{set;get;}
        // Regular / Gift (không quyết định việc hiển thị, xem IsActive)
        public ProductType ProductType{set;get;} = ProductType.Regular;
        // s15v F&B: có tồn riêng / làm khi gọi (theo định lượng) / không theo dõi (ProductStockTrackingRules)
        public ProductStockTracking StockTracking{set;get;} = ProductStockTracking.Stocked;
        // 2026-11-01 (CM6): false = không nhận trả vì đổi ý / không giống hình (đồ lót, mỹ phẩm đã mở…); lỗi / giao sai vẫn nhận
        public bool ChangeOfMindReturnable{set;get;} = true;
        // Không map EF: spec của product đi qua PackagingSpec.ProductId (nhiều spec theo Quantity);
        // map navigation này tạo thêm quan hệ 1-1 với cột shadow ProductId1
        [NotMapped]
        public virtual PackagingSpec PackagingSpec{set;get;} =null!;
        public virtual ICollection<ProductVariants> ProductVariants { get; set; }
            = new List<ProductVariants>();

        public virtual ICollection<ProductImage> ProductImages { get; set; }
            = new List<ProductImage>();
        public virtual ICollection<ProductAttribute> ProductAttributes { get; set; }
                  = new List<ProductAttribute>();
        public virtual ICollection<ProductTag> ProductTags { set; get; } = new List<ProductTag>();

    }
}