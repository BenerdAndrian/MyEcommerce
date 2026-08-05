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
        public int ProductID{set;get;}
        [Required]
        [StringLength(100)]
        public string ProductName{set;get;}
        // [Column(TypeName = "money")]
        [Precision(18,2)]
        [Range(0.01, double.MaxValue)]
        public decimal Price{set;get;}
        [StringLength(maximumLength: 200)]
        public string Description{set;get;}
        public void PrintInfo()=>System.Console.WriteLine($"{ProductID} - {ProductName} - {Price} - {Description}");
        public ICollection<CategoryItem> CategoryItems { get; set; }//optional, thêm để truy cập thông tin bảng trung gian dựa trên thông tin bảng chính dễ hơn
    }
}