using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class UserVoucherRepository
    : BaseRepository<UserVoucher>,
      IUserVoucherRepository
{
    public UserVoucherRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<UserVoucher?>
        GetByUserIdAndVoucherIdAsync(
            int userId,
            int voucherId)
    {
        return await _dbSet
            .Include(x => x.User)
            .FirstOrDefaultAsync(
                x =>
                    x.UserId == userId &&
                    x.PromotionVoucherId == voucherId);
    }

    public async Task<IEnumerable<UserVoucher>>
        GetByVoucherIdAsync(
            int voucherId)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.User)
            .Where(
                x =>
                    x.PromotionVoucherId == voucherId)
            .OrderByDescending(
                x => x.IssuedAt)
            .ToListAsync();
    }

    public async Task<List<UserVoucher>> GetByUserIdWithVoucherAsync(int userId)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.PromotionVoucher)
                .ThenInclude(x => x.Promotion)
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.IssuedAt)
            .ToListAsync();
    }
}
