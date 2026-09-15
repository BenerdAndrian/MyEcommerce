public class UpdatePackagingSpecDto
{
    public decimal Weight { get; set; }
    public decimal Width { get; set; }
    public decimal Length { get; set; }
    public decimal Height { get; set; }

    public IFormFile? Image { get; set; }

    public string? Description { get; set; }
}