public class UpdateTagDto
{
    public int TagId { set; get; }
    public string TagCode { set; get; } = null!;
    public string? Title { set; get; }
    public string Description { set; get; } = null!;
    public string Slug { set; get; } = null!;
  
}