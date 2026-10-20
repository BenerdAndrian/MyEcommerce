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
        public int? BrandId{set;get;}
        public ProductType ProductType{set;get;} = ProductType.Regular;
        // Mặc định đang bán (trước đây không set → mọi sản phẩm tạo qua API là IsActive = false)
        public bool IsActive{set;get;} = true;
}