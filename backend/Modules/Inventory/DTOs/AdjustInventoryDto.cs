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

    // s15k: chọn mẫu lý do (ReasonPurpose.InventoryAdjust) và/hoặc tự nhập (ít nhất một)
    public int? ReasonTemplateId { get; set; }

    [StringLength(100)]
    public string? Reason { get; set; }
}