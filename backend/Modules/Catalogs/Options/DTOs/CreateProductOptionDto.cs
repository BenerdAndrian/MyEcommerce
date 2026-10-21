using System.ComponentModel.DataAnnotations;

public class CreateProductOptionDto
{

    // Bỏ trống khi dùng mẫu (TemplateId) → lấy tên mẫu
    [StringLength(50, ErrorMessage = "Tên option không được vượt quá 50 ký tự.")]
    public string? Name { get; set; }

    // O2: sao chép từ mẫu option (thư viện). TemplateValueIds rỗng = mọi giá trị của mẫu; Values = giá trị tự gõ thêm
    public int? TemplateId { get; set; }
    public List<int> TemplateValueIds { get; set; } = new();

    // Giá trị tạo cùng option (theo thứ tự hiển thị); có thể thêm sau qua api/product-options/{id}/values
    public List<string> Values { get; set; } = new();

    // Bắt buộc khi sản phẩm đã có variant: giá trị gán cho MỌI variant hiện có (vd "Đen"), để variant vẫn đủ mọi option
    // (variant mặc định của sản phẩm đơn trở thành variant "Đen", giữ SKU / tồn / lịch sử). Tự thêm vào Values nếu thiếu.
    [StringLength(100)]
    public string? ValueForExistingVariants { get; set; }
}