using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ef
{
    [Table("ProductImage")]
    public class ProductImage : Entity
    {
       

        [Required]
        public int ProductID { get; set; }

        [ForeignKey(nameof(ProductID))]
        public virtual Product Product { get; set; } = null!;
        // null = ảnh chung của sản phẩm (dùng cho mọi variant); có giá trị = ảnh riêng của variant đó (user, s13)
        public int? ProductVariantID{set;get;}
        public virtual ProductVariants? ProductVariants{set;get;}
        
        [Required]
        [MaxLength(500)]
        public string ImageUrl { get; set; } = null!;

        public string? PublicId { get; set; }

        public bool IsPrimary { get; set; } = false;

        public int DisplayOrder { get; set; } = 0;
    }
}