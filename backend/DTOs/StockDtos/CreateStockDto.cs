using System.ComponentModel.DataAnnotations;

public class CreateStockDto
{
    
    [Required(ErrorMessage = "phải có id sản phẩm")]
    public int ProductVariantID{set;get;}
    [Required(ErrorMessage = "Sản phẩm phải có nơi chứa")]
    public int WarehouseID{set;get;}

    [Required]
    [Range(0,int.MaxValue, ErrorMessage = "Số lượng tồn kho phải lớn hơn hoặc bằng 0.")]
    public int ProductQuantity{set;get;}

}