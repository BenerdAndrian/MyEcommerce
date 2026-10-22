using System.ComponentModel.DataAnnotations;

public class CreateProductVariantDto
{

    // Bỏ trống → tự sinh SP{productId}[-n] (s15d)
    [StringLength(100, ErrorMessage = "SKU không được vượt quá 100 ký tự.")]
    public string? SKU { get; set; }

    // Mã vạch EAN/UPC của hãng hoặc mã nội bộ; bỏ trống = chưa có
    [StringLength(BarcodeRules.MaxLength)]
    public string? Barcode { get; set; }

    [Required]
    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Giá phải lớn hơn hoặc bằng 0.")]
    public decimal Price { get; set; }

    // Một giá trị cho mỗi option của sản phẩm; rỗng = variant mặc định của sản phẩm không có option (VariantOptionRules)
    public List<int> OptionValueIDs { get; set; } = new();

    // Tồn ban đầu theo kho; không gửi = 0 ở mọi kho
    public List<InitialStockDto> InitialStocks { get; set; } = new();
}