using System.ComponentModel.DataAnnotations;

public class UpdateCartItemQuantityRequest
{
    [Range(
        0,
        int.MaxValue,
        ErrorMessage = "Số lượng không được âm.")]
    public int Quantity { get; set; }
    
    public List<PromotionImplementation> Implementations { get; set; } = [];

    public List<int> SelectedCartItemIds { get; set; } = [];
}