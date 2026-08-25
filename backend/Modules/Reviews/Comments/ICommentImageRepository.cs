using es;

public interface ICommentImageRepository : IBaseRepository<CommentImage>
{
    Task<List<CommentImage>> GetImagesByCommentId(int commentId);
}