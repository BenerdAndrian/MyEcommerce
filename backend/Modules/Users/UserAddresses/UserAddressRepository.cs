using ef;
using Microsoft.EntityFrameworkCore;

public class UserAddressRepository : BaseRepository<UserAddress>, IUserAddressRepository
{
    public UserAddressRepository(StoreDbContext context):base(context){}

    public async Task<List<UserAddress>> GetUserAddressesByUserIdAsync(int userId)
    {
        // s15t: Include Country — trước đây thiếu nên danh sách trả countryName rỗng
        return await _dbSet
            .Include(x => x.Country)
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

}
