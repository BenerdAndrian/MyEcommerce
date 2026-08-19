using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Category")]
    public class Category
    {
        [Key]
        public int CategoryID{set;get;}
        [Required]
        [StringLength(100)]
        public string CategoryName{set;get;}
        [StringLength(200)]
        public string CategoryDescription{set;get;}
        public virtual ICollection<Product> Products { get; set; } = new List<Product>();
    }
}