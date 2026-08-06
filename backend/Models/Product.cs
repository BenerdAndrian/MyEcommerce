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

    [Precision(18,2)]
    [Range(0.01, double.MaxValue)]
    public decimal Price { get; set; }

    [StringLength(200)]
    public string Description { get; set; } = string.Empty;

    public int CategoryID { get; set; }
    [Required]
    [ForeignKey(nameof(CategoryID))]
    public virtual Category Category { get; set; } = null!;
}
}