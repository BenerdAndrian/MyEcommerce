public class WishlistItemResponseDto
{
    public int ProductId{set;get;}
    public string ProductName{set;get;}=null!;
    public string PrimaryImage{set;get;}=null!;
    public decimal MinPrice{set;get;}
    public decimal MaxPrice{set;get;}
    public string Description{set;get;} = null!;
}