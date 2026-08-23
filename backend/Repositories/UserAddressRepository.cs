using ef;
using Microsoft.EntityFrameworkCore;

public class UserAddressRepository : BaseRepository<UserAddress>, IUserAddressRepository
{
    public UserAddressRepository(StoreDbContext context):base(context){}

    public async Task ToggleUserAddressDefaultAsync(int addressId)
    {
        var userAddress = await _dbSet.FirstOrDefaultAsync(x=>x.AddressID == addressId);
        if(userAddress != null) userAddress.IsDefault = !userAddress.IsDefault;
    }
    public async Task<List<UserAddress>> GetUserAddressesByUserIdAsync(int UserId)
    {
        var userAddresses = await _dbSet.Where(x=>x.UserID == UserId).ToListAsync();
        if(!userAddresses.Any()) return [];
        return userAddresses;
    }

    public async Task<UserAddress?> GetCurrentDefaultAddressAsync()
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.IsDefault == true);
    }
}