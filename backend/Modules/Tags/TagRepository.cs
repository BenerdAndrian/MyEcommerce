using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class TagRepository : BaseRepository<Tag>, ITagRepository
{
    public TagRepository(StoreDbContext _context):base(_context){}



    public async Task<Tag?> GetTagByIdAsync(int tagId)
    {
        return await _dbSet.Include(x=>x.ProductTags)
        .ThenInclude(x=>x.Product)
        .FirstOrDefaultAsync(x=>x.TagId == tagId);
    }
    public async Task<List<Tag>> GetByIDsAsync(List<int> tagIds)
    {
        return await _dbSet.Where(x=>tagIds.Contains(x.TagId)).ToListAsync();
    }
    public async Task<Tag?> GetSameTag(string slug, string Title,string TagCode)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.Slug == slug || x.Title == Title || x.TagCode == TagCode);
    }
}