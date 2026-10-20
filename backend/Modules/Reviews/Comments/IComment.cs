public interface ICommentService
{
    // =========================================================
    // GET
    // =========================================================

    Task<IEnumerable<CommentResponseDto>> GetAllComments();

    Task<IEnumerable<CommentResponseDto>> GetCommentsByProductId(
        int productId);

    Task<IEnumerable<CommentResponseDto>> GetCommentsByUserId(
        int userId);

    Task<CommentDetailsResponseDto> GetCommentById(
        int commentId);
    Task DeleteCommentImages(int CommentImageId);

    // Kết quả từng ảnh (Uploaded/Failed); ảnh lỗi không làm hỏng comment
    Task<UploadImagesResponseDto> AddCommentImages(int commentId,AddCommentImagesDto dto);
    // =========================================================
    // POST
    // =========================================================

    // Trả lời 1 cấp: POST api/comments/{id}/replies
    Task<UploadImagesResponseDto> ReplyToComment(int commentId, CreateCommentDto dto);

    Task<UploadImagesResponseDto> CreateComment(
        int productId,
        CreateCommentDto dto);


    // =========================================================
    // PATCH
    // =========================================================

    Task UpdateComment(
        int commentId,
        UpdateCommentDto dto);

    Task ActivateComment(
        int commentId);

    Task DeactivateComment(
        int commentId);


    // =========================================================
    // DELETE
    // =========================================================

    Task DeleteComment(
        int commentId);


    // =========================================================
    // LIKE
    // =========================================================

    Task LikeComment(
        int commentId);

    Task UnlikeComment(
        int commentId);
}