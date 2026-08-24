using es;

public interface ICommentLikeRepository : IBaseRepository<CommentLike>
{
    Task<CommentLike?> GetCommentLikeByUserAndCommentId(int commentId,int userId);
}