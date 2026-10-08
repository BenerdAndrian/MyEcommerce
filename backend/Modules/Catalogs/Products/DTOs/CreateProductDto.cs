using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

public class CreateProductDto
{
        [Required]
        [StringLength(100)]
        public string ProductName{set;get;}
        // [Column(TypeName = "money")]
        [StringLength(maximumLength: 200)]
        public string Description{set;get;}      
        [NotNull]
        public int CategoryID{set;get;}
}