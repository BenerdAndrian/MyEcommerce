using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CategoryItem")]
    public class CategoryItem
    {
        [Key]
        public int CategoryItemID{set;get;}
        public int CategoryID{set;get;}
        [ForeignKey("CategoryID")]
        [Required]
        public virtual Category Category{set;get;}

        public int ProductID{set;get;}

        [ForeignKey("ProductID")]
        [Required]
        public virtual Product Product{set;get;}
        public ICollection<Product> Products { get; set; }
        public void PrintInfo()=>System.Console.WriteLine($"{CategoryItemID} - {CategoryID} - {ProductID}");
    }
}