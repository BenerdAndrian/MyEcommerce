public interface IUserAddressRepository : IBaseRepository<UserAddress>
{
    Task ToggleUserAddressDefaultAsync(int addressId);
    Task<List<UserAddress>> GetUserAddressesByUserIdAsync(int UserId);
    Task<UserAddress?> GetCurrentDefaultAddressAsync();
}