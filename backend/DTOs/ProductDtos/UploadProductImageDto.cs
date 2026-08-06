public class UploadProductImageDto
{

    public bool IsPrimary { get; set; }

    public IFormFile Image { get; set; } = null!;
}