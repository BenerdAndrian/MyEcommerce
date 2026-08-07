using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

public class UpdateProductDto
{
        [Required]
        [StringLength(100)]
        public string ProductName{set;get;}
        // [Column(TypeName = "money")]
        [NotNull]
        public int CategoryID{set;get;}
        [StringLength(maximumLength: 200)]
        public string Description{set;get;}

}