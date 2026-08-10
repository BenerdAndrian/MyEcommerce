public class CartResponseDto
{
    public int CartId{set;get;}
    public ProductVariants ProductVariant{set;get;} =null!;
    public int Quantity{set;get;}

}