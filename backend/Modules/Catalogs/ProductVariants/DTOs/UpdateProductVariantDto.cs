using System.ComponentModel.DataAnnotations;

public class UpdateProductVariantDto
{
    [Required(ErrorMessage = "SKU không được để trống.")]
    [StringLength(100, ErrorMessage = "SKU không được vượt quá 100 ký tự.")]
    public string SKU { get; set; } = null!;

    // null / không gửi = giữ mã hiện tại; "" = xóa mã; giá trị khác = đổi mã
    [StringLength(BarcodeRules.MaxLength)]
    public string? Barcode { get; set; }

    [Required]
    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Giá phải lớn hơn hoặc bằng 0.")]
    public decimal Price { get; set; }
    
    
    // Một giá trị cho mỗi option của sản phẩm; rỗng = variant mặc định (VariantOptionRules)
    public List<int> OptionValueIDs { get; set; } = new();
}