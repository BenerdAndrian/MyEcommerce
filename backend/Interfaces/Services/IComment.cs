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

    Task AddCommentImages(int commentId,AddCommentImagesDto dto);
    // =========================================================
    // POST
    // =========================================================

    Task CreateComment(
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