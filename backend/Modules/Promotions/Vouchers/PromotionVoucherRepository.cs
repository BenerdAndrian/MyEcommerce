using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PromotionVoucherRepository : BaseRepository<PromotionVoucher>, IPromotionVoucherRepository
{
    public PromotionVoucherRepository(StoreDbContext _context):base(_context){}

    public async Task<List<PromotionVoucher>> GetByVoucherIdsAsync(List<int> voucherIds)
    {
        if (voucherIds.Count == 0)
            return [];

        return await _dbSet
            .AsNoTracking()
            .Where(x => voucherIds.Contains(x.Id))
            .Include(x => x.Promotion).ThenInclude(p => p.PromotionRules)
            .Include(x => x.Promotion).ThenInclude(p => p.PromotionRewards)
            .Include(x => x.Promotion).ThenInclude(p => p.PromotionTargets)
            .AsSplitQuery()
            .ToListAsync();
    }

    public Task<List<PromotionVoucher>> GetForCheckoutReconcileAsync(List<int> voucherIds)
    {
        return GetByVoucherIdsAsync(voucherIds);
    }
}
