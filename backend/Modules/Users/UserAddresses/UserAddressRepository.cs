using ef;
using Microsoft.EntityFrameworkCore;

public class UserAddressRepository : BaseRepository<UserAddress>, IUserAddressRepository
{
    public UserAddressRepository(StoreDbContext context):base(context){}

    public async Task<List<UserAddress>> GetUserAddressesByUserIdAsync(int userId)
    {
        return await _dbSet
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.IsDefault)
            .ThenBy(x => x.Id)
            .ToListAsync();
    }

    public async Task<UserAddress?> GetCurrentDefaultAddressAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .Include(x => x.Country)
            .FirstOrDefaultAsync(
                x => x.UserId == userId && x.IsDefault,
                cancellationToken);
    }

    public async Task<UserAddress?> GetByIdAndUserIdAsync(
        int addressId,
        int userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .Include(x => x.Country)
            .FirstOrDefaultAsync(
                x => x.Id == addressId && x.UserId == userId,
                cancellationToken);
    }

    public async Task<List<UserAddress>> GetForCheckoutReconcileAsync(List<int> addressIds)
    {
        if (addressIds.Count == 0)
            return [];

        return await _dbSet
            .AsNoTracking()
            .Where(x => addressIds.Contains(x.Id))
            .ToListAsync();
    }
}
