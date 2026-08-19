using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ef
{
    [Table("ProductImage")]
    public class ProductImage
    {
        [Key]
        public int ProductImageID { get; set; }

        [Required]
        public int ProductID { get; set; }

        [ForeignKey(nameof(ProductID))]
        public virtual Product Product { get; set; } = null!;
        public int ProductVariantID{set;get;}
        public virtual ProductVariants? ProductVariants{set;get;} = null!;
        
        [Required]
        [MaxLength(500)]
        public string ImageUrl { get; set; } = null!;

        public string? PublicId { get; set; }

        public bool IsPrimary { get; set; } = false;

        public int DisplayOrder { get; set; } = 0;
    }
}