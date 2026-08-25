public class CreateTagDto
{
    public string TagCode { set; get; } = null!;
    public string? Title { set; get; }
    public string Description { set; get; } = null!;
    public string Slug { set; get; } = null!;
  
}