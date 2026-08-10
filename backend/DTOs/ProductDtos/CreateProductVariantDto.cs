using System.ComponentModel.DataAnnotations;

public class CreateProductVariantDto
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "ProductID không hợp lệ.")]
    public int ProductID { get; set; }

    [Required(ErrorMessage = "SKU không được để trống.")]
    [StringLength(100, ErrorMessage = "SKU không được vượt quá 100 ký tự.")]
    public string SKU { get; set; } = null!;

    [Required]
    [Range(typeof(decimal), "0", "9999999999999999.99",
        ErrorMessage = "Giá phải lớn hơn hoặc bằng 0.")]
    public decimal Price { get; set; }

    public int SoldQuantity{set;get;}

    [Required(ErrorMessage = "Danh sách OptionValue không được để trống.")]
    [MinLength(1, ErrorMessage = "Phải chọn ít nhất một OptionValue.")]
    public List<int> OptionValueIDs { get; set; } = new();
}