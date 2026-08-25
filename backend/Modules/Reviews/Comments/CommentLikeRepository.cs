using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CommentLikeRepository : BaseRepository<CommentLike>, ICommentLikeRepository
{
    public CommentLikeRepository(StoreDbContext _context) : base(_context){}
    public async Task<CommentLike?> GetCommentLikeByUserAndCommentId(int commentId,int userId)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.CommentId == commentId && x.UserId == userId);             
    }
}