using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ef
{
    [Table("ProductImage")]
    public class ProductImage
    {
        [Key]
        public int ProductImageID{set;get;}
        public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        [Required]
        public virtual Product Product{set;get;}
        public string ImageUrl{set;get;}
    }
}