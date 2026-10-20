public class SuccessUploadResDto
{
    public int CommentImageId { get; set; }

    public string ImageUrl { get; set; } = "";
    public string PublicId{set;get;} = null!;

}

public class FailedUploadResDto
{
    public string FileName { get; set; } = "";

    public string Message { get; set; } = "";
}

public class UploadImagesResponseDto
{
    // Id bình luận vừa tạo / vừa trả lời (FE cuộn tới, gắn ảnh sau). null với thao tác chỉ thêm ảnh.
    public int? CommentId { get; set; }

    public List<SuccessUploadResDto> Uploaded { get; set; } = [];

    public List<FailedUploadResDto> Failed { get; set; } = [];
}