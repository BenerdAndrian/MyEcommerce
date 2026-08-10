using System.ComponentModel.DataAnnotations;

public class ReleaseInventoryDto
{
    [Range(1, int.MaxValue,
        ErrorMessage = "ProductVariantID phải lớn hơn 0.")]
    public int ProductVariantID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "WarehouseID phải lớn hơn 0.")]
    public int WarehouseID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "Số lượng hàng release phải lớn hơn 0.")]
    public int ReleasedProductQuantity { get; set; }

    // Thêm sau khi có Order
    // public int OrderID { get; set; }
}