public class AddCampaignImageDto
{
    public string? ImageTitle{set;get;}
    public IFormFile Image{set;get;}=null!;
    public string? Description{set;get;}
    public DateTime UploadedAt{set;get;}
    
}