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
        [Required]
        [ForeignKey(nameof(CategoryID))]
        public virtual Category Category { get; set; } = null!;
        public int? BrandId { set; get; }
        public virtual Brand? Brand { set; get; }
        public bool IsActive{set;get;}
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