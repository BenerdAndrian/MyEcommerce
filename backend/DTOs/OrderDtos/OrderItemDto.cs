using System.ComponentModel.DataAnnotations;

public class OrderItemDto
{
    [Range(1, int.MaxValue)]
    public int ProductVariantId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}