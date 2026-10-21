// Sửa giá trị thông số của sản phẩm / variant (s15e): chỉ ô đúng kiểu của attribute được dùng
public class UpdateAttributeValueDto
{
    public string? ValueString { get; set; }

    public decimal? ValueDecimal { get; set; }

    public bool? ValueBool { get; set; }

    public int? ValueInt { get; set; }
}
