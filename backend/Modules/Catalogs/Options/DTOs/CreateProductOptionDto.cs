using System.ComponentModel.DataAnnotations;

public class CreateProductOptionDto
{

    [Required(ErrorMessage = "Tên option không được để trống.")]
    [StringLength(50, ErrorMessage = "Tên option không được vượt quá 50 ký tự.")]
    public string Name { get; set; } = null!;

    // Giá trị tạo cùng option (theo thứ tự hiển thị); có thể thêm sau qua api/product-options/{id}/values
    public List<string> Values { get; set; } = new();

    // Bắt buộc khi sản phẩm đã có variant: giá trị gán cho MỌI variant hiện có (vd "Đen"), để variant vẫn đủ mọi option
    // (variant mặc định của sản phẩm đơn trở thành variant "Đen", giữ SKU / tồn / lịch sử). Tự thêm vào Values nếu thiếu.
    [StringLength(100)]
    public string? ValueForExistingVariants { get; set; }
}