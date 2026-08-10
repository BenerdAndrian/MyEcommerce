using System.ComponentModel.DataAnnotations;

public class AddToCartDto
{
    [Range(1, int.MaxValue,
        ErrorMessage = "ProductVariantId phải lớn hơn 0.")]
    public int ProductVariantId { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "Số lượng phải lớn hơn 0.")]
    public int Quantity { get; set; }

}