using System.ComponentModel.DataAnnotations;
public class AdjustInventoryDto
{
    [Range(1, int.MaxValue,
        ErrorMessage = "ProductVariantID phải lớn hơn 0.")]
    public int ProductVariantID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "WarehouseID phải lớn hơn 0.")]
    public int WarehouseID { get; set; }

    [Range(int.MinValue, int.MaxValue,
        ErrorMessage = "số lượng cập nhật phải là số nguyên")]
    public int AdjustProductQuantity { get; set; }

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Reason { get; set; } = null!;
}