using System.ComponentModel.DataAnnotations;

public class AddToCartDto
{
    [Range(1, int.MaxValue,
        ErrorMessage = "ProductVariantId phải lớn hơn 0.")]
    public int ProductVariantId { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "Số lượng phải lớn hơn 0.")]
    public int Quantity { get; set; }

    // s15v 1d-online: tùy chọn chế biến (chỉ cần lựa chọn khác mặc định); cùng món khác tùy chọn = dòng giỏ khác
    public List<int>? ModifierOptionIds { get; set; }

}