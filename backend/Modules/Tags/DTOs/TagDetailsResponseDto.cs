public class TagDetailsResponseDto
{
    public int TagId { set; get; }
    public string TagCode { set; get; } = null!;
    public string? Title { set; get; }
    public string Description { set; get; } = null!;
    public string Slug { set; get; } = null!;
    public int ProductCounts{set;get;}
    public bool IsActive { set; get; }
    public DateTime CreatedAt { set; get; }
    public List<ProductTagResponseDto> Products {set;get;}=null!;

}
