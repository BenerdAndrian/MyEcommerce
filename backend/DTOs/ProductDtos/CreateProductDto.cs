using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

public class CreateProductDto
{
        [Required]
        [StringLength(100)]
        public string ProductName{set;get;}
        // [Column(TypeName = "money")]
        [Precision(18,2)]
        [Range(0.01, double.MaxValue)]
        public decimal Price{set;get;}
        [StringLength(maximumLength: 200)]
        public string Description{set;get;}

}