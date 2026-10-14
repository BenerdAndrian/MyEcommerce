using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class TagRepository : BaseRepository<Tag>, ITagRepository
{
    public TagRepository(StoreDbContext _context):base(_context){}



    public async Task<Tag?> GetTagByIdAsync(int tagId)
    {
        // Chi tiết tag cần giá/ảnh sản phẩm: trước s12 thiếu Include → Min trên tập rỗng → 500
        return await _dbSet.Include(x=>x.ProductTags)
        .ThenInclude(x=>x.Product).ThenInclude(x => x.ProductVariants)
        .Include(x=>x.ProductTags)
        .ThenInclude(x=>x.Product).ThenInclude(x => x.ProductImages)
        .FirstOrDefaultAsync(x=>x.Id == tagId);
    }
    public async Task<List<Tag>> GetByIDsAsync(List<int> tagIds)
    {
        return await _dbSet.Where(x=>tagIds.Contains(x.Id)).ToListAsync();
    }
    public async Task<Tag?> GetSameTag(string slug, string Title,string TagCode)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.Slug == slug || x.Title == Title || x.TagCode == TagCode);
    }
}