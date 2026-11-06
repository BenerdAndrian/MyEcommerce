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
        // s15v F&B: Recipe / None không có tồn riêng (không nhận InitialStocks)
        public ProductStockTracking StockTracking{set;get;} = ProductStockTracking.Stocked;
        // 2026-11-01 (CM6): false = không nhận trả vì đổi ý / không giống hình
        public bool ChangeOfMindReturnable{set;get;} = true;
        // Mặc định đang bán (trước đây không set → mọi sản phẩm tạo qua API là IsActive = false)
        public bool IsActive{set;get;} = true;

        // s15d: thứ được bán là variant. false (mặc định) = sản phẩm không có tùy chọn → tạo luôn 1 variant mặc định
        // từ Price / Sku / InitialStocks. true = admin thêm option rồi tạo các variant theo tổ hợp.
        public bool HasOptions{set;get;}

        [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Giá phải lớn hơn hoặc bằng 0.")]
        public decimal? Price{set;get;}

        // Bỏ trống → tự sinh SP{productId}
        [StringLength(100, ErrorMessage = "SKU không được vượt quá 100 ký tự.")]
        public string? Sku{set;get;}

        // Mã vạch có sẵn trên bao bì (quét hoặc nhập) cho variant mặc định; bỏ trống → hệ thống gán EAN-13 nội bộ
        [StringLength(BarcodeRules.MaxLength)]
        public string? Barcode{set;get;}

        public List<InitialStockDto> InitialStocks{set;get;} = new();

        // O2: tạo luôn option (cần HasOptions = true; thường từ mẫu của danh mục) và thông số cấp sản phẩm trong 1 request
        public List<CreateProductOptionDto> Options{set;get;} = new();
        public List<CreateProductAttributeDto> Attributes{set;get;} = new();

        // Sản phẩm không tùy chọn: thông số cấp phiên bản của variant mặc định (bắt buộc của danh mục phải có).
        // Có tùy chọn → nhập theo từng phiên bản khi tạo / sinh phiên bản.
        public List<CreateProductAttributeDto> VariantAttributes{set;get;} = new();
}