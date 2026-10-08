//DTO trả về sau khi upload lên cloud, client thường k nên biết publicId, DTO này chỉ nên sử dụng nội bộ backend để xử lý
public class UploadImageToCloudDto
{
    public bool IsPrimary{set;get;} = false;
    public string Url { get; set; } = "";

    public string PublicId { get; set; } = "";
}