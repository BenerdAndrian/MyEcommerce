using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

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
        public ICollection<CategoryItem> CategoryItems { get; set; } // cái này optional, nếu thêm navigation bảng trung gian CategoryItem này vô 2 bảng của bảng trung gian này thì giúp cho việc truy cập thông tin bảng trung gian của bảng chính này dễ hơn: Category.CategoryItems sẽ hiển thị các record của Category này có trong CategoryItem
        
        public string CategoryDescription{set;get;}
    
    }
}