public class SuccessUploadCommentImageResDto
{
    public int CommentImageId { get; set; }

    public string ImageUrl { get; set; } = "";
    public string PublicId{set;get;} = null!;

}

public class FailedUploadCommentImageResDto
{
    public string FileName { get; set; } = "";

    public string Message { get; set; } = "";
}

public class UploadCommentImagesResponseDto
{
    public List<SuccessUploadCommentImageResDto> Uploaded { get; set; } = [];

    public List<FailedUploadCommentImageResDto> Failed { get; set; } = [];
}