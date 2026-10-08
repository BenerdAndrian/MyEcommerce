namespace Features.Comments.Contracts;

public interface ICommentImageService
{
    Task<UploadImagesResponseDto> UploadCommentImagesAsync(
        int commentId,
        List<IFormFile> files,
        string folder);
}