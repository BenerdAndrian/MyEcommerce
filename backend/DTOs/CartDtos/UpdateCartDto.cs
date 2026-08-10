
public class UpdateCartDto
{
    public int UserId{set;get;}
    public int CartId{set;get;}
    public ProductVariants ProductVariant{set;get;} =null!;
    public int Quantity{set;get;}

}