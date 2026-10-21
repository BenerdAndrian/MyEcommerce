//Lấy thông tin cụ thể chi tiết của một product variant
public class GetProductVariantOptionValueResponseDto
{
    public int ProductId{set;get;}
    public string ProductName{set;get;} = null!;
    public int TotalAvailableQuantity{set;get;}
    public List<OptionValueDto> OptionValues{set;get;}=new();
    // Thông số kỹ thuật riêng của variant (s15e)
    public List<ProductVariantSpecificationResponseDto> Specifications{set;get;}=new();
}
public class OptionValueDto
{
    public int OptionId{set;get;}
    public int OptionValueID{set;get;}
    public string? OptionName{set;get;} = null!;
    public string OptionValueName{set;get;} = null!;
}