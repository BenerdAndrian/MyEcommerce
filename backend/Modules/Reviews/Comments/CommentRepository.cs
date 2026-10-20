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
        // Kèm các trả lời đang hiện (người trả lời + số ảnh) để màn chi tiết hiển thị cả luồng
        return await _dbSet.Include(x=>x.Product)
                           .Include(x=>x.User)
                           .Include(x=>x.CommentImages)
                           .Include(x=>x.Replies.Where(r=>r.IsActive)).ThenInclude(r=>r.User)
                           .Include(x=>x.Replies.Where(r=>r.IsActive)).ThenInclude(r=>r.CommentImages)
                           .AsSplitQuery()
                           .FirstOrDefaultAsync(x=>x.Id == commentId);
    }
    public async Task<List<Comment>>GetCommentsByUserId(int userId)
    {
        return await _dbSet.Include(x=>x.Product)
                        .Include(x=>x.User)
                        .Include(x=>x.CommentImages)
                        // Công khai: comment bị ẩn (kiểm duyệt/report được chấp nhận) không hiện
                        .Where(x=>x.UserId == userId && x.IsActive)
                        .ToListAsync();
    }
    // Chỉ bình luận gốc đang hiện (mới nhất trước), mỗi cái kèm trả lời đang hiện; trả lời của bình luận gốc
    // bị ẩn cũng ẩn theo. Split query: tránh JOIN nhân số dòng (gốc × ảnh × trả lời × ảnh trả lời).
    public async Task<List<Comment>> GetCommentsByProductId(int productId)
    {
        return await _dbSet.AsNoTracking()
                           .Include(x=>x.Product)
                           .Include(x=>x.User)
                           .Include(x=>x.CommentImages)
                           .Include(x=>x.Replies.Where(r=>r.IsActive)).ThenInclude(r=>r.User)
                           .Include(x=>x.Replies.Where(r=>r.IsActive)).ThenInclude(r=>r.CommentImages)
                           .Where(x=>x.ProductId == productId && x.IsActive && x.ParentCommentId == null)
                           .OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id)
                           .AsSplitQuery()
                           .ToListAsync();
    }

    // Lượt thích: cập nhật nguyên tử trong SQL (không đọc-sửa-ghi) → 2 lượt thích cùng lúc không mất số
    public async Task AdjustLikeCountAsync(int commentId, int delta)
    {
        await _dbSet
            .Where(x => x.Id == commentId && x.LikeCount + delta >= 0)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LikeCount, x => x.LikeCount + delta));
    }

    public async Task<List<int>> GetReplyIdsAsync(int rootCommentId)
    {
        return await _dbSet.AsNoTracking()
            .Where(x => x.ParentCommentId == rootCommentId)
            .Select(x => x.Id)
            .ToListAsync();
    }
}
