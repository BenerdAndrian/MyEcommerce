using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Category")]
    public class Category : BaseEntity
    {
        
        [Required]
        [StringLength(100)]
        public string CategoryName{set;get;} = null!;
        [StringLength(200)]
        public string? CategoryDescription{set;get;}
        public virtual ICollection<Product> Products { get; set; } = new List<Product>();
    }
}