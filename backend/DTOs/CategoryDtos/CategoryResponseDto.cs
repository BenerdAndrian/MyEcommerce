public class CategoryResponseDto
{
    public int CategoryID{set;get;}
    public string CategoryName{set;get;} = string.Empty;

    public string? ImageUrl{get;set;}
    public string CategoryDescription{set;get;} = string.Empty;
}