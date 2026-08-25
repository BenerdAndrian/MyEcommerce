using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class RankRepository : BaseRepository<Rank>, IRankRepository
{
    public RankRepository(StoreDbContext _context) : base(_context)
    {
    }
    
    public async Task<bool> IsDuplicatedRank(int rankId, string RankName)
    {
        return await _dbSet.AnyAsync(x=>x.RankId != rankId && x.RankName == RankName);
    }

      public async Task<Rank?> GetByNameAsync(string rankName)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x => x.RankName == rankName);
    }

    public async Task<List<Rank>> GetAllRanksAsync()
    {
        return await _dbSet
            .ToListAsync();
    }

    public async Task<Rank?> GetRankByIdAsync(int id)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x => x.RankId == id);
    }

   
}