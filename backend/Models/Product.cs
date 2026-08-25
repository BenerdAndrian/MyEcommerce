using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;
using Microsoft.EntityFrameworkCore;

namespace ef
{
    [Table("Product")]
    public class Product
    {
        [Key]
        public int ProductID { get; set; }

        [Required]
        [StringLength(100)]
        public string ProductName { get; set; } = string.Empty;

        [StringLength(200)]
        public string Description { get; set; } = string.Empty;
        public int CategoryID { get; set; }
        [Required]
        [ForeignKey(nameof(CategoryID))]
        public virtual Category Category { get; set; } = null!;

        public virtual ICollection<ProductVariants> ProductVariants { get; set; }
            = new List<ProductVariants>();

        public virtual ICollection<ProductImage> ProductImages { get; set; }
            = new List<ProductImage>();

        public virtual ICollection<ProductTag> ProductTags{set;get;} = new List<ProductTag>();
    }
}