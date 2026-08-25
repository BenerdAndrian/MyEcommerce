//danh sách product có tagId
public class ProductTagResponseDto
{
    public int ProductId{set;get;}
    public string ProductName{set;get;}=null!;
    public decimal ProductMinPrice{set;get;}
    public decimal ProductMaxPrice{set;get;}
    public string ProductDescription{set;get;}=null!;
    public string? PrimaryImage{set;get;} = null!;

}