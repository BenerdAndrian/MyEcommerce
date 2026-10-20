using es;

public interface ICommentRepository : IBaseRepository<Comment>
{
    Task<List<Comment>>GetAllCommentsAsync();
    Task<List<Comment>> GetCommentsByProductId(int productId);
    Task<List<Comment>>GetCommentsByUserId(int userId);
    Task<Comment?> GetCommentById(int commentId);
    Task AdjustLikeCountAsync(int commentId, int delta);
    Task<List<int>> GetReplyIdsAsync(int rootCommentId);
}