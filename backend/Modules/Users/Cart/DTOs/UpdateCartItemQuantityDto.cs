

using System.ComponentModel.DataAnnotations;

public class UpdateCartItemQuantityDto
{
    [Range(0,int.MaxValue,ErrorMessage = "số lượng không được âm")]
    public int Quantity{set;get;}
}