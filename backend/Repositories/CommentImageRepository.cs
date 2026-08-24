using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CommentImageRepository : BaseRepository<CommentImage>, ICommentImageRepository
{
    public CommentImageRepository(StoreDbContext _context) : base(_context){}
    public async Task<List<CommentImage>> GetImagesByCommentId(int commentId)
    {
        return await _dbSet.Where(x=>x.CommentId == commentId)
                           .ToListAsync();
                            
            }
}