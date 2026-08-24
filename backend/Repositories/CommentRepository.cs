using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CommentRepository : BaseRepository<Comment>, ICommentRepository
{
    public CommentRepository(StoreDbContext _context) : base(_context){}
    public async Task<List<Comment>> GetAllCommentsAsync()
    {
        return await _dbSet.Include(x=>x.Product)
                           .Include(x=>x.User)
                           .Include(x=>x.CommentImages)
                           .ToListAsync();
    }
    public async Task<Comment?> GetCommentById(int commentId)
    {
            var comment = await _dbSet.Include(x=>x.Product)
                           .Include(x=>x.User)
                           .Include(x=>x.CommentImages)
                           .FirstOrDefaultAsync(x=>x.CommentId == commentId);
                
           return comment;
                           
    }
    public async Task<List<Comment>>GetCommentsByUserId(int userId)
    {
        return await _dbSet.Include(x=>x.Product)
                        .Include(x=>x.User)
                        .Include(x=>x.CommentImages)
                        .Where(x=>x.UserId == userId)
                        .ToListAsync();
    }
    public async Task<List<Comment>> GetCommentsByProductId(int productId)
    {
        return await _dbSet.Include(x=>x.Product)
                           .Include(x=>x.User)
                           .Include(x=>x.CommentImages)
                           .Where(x=>x.ProductId == productId)
                           .ToListAsync();
                         
    }
}