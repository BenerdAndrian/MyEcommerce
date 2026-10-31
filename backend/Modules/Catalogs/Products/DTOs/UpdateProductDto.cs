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
        // null = bỏ thương hiệu
        public int? BrandId{set;get;}
        // null = giữ nguyên
        public ProductType? ProductType{set;get;}
        // null = giữ nguyên; đổi sang Recipe / None cần tồn = 0 ở mọi kho (409)
        public ProductStockTracking? StockTracking{set;get;}
        // 2026-11-01 (CM6): null = giữ nguyên
        public bool? ChangeOfMindReturnable{set;get;}
        public bool? IsActive{set;get;}
}