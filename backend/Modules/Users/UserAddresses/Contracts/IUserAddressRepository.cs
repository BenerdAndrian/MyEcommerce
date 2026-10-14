public interface IUserAddressRepository : IBaseRepository<UserAddress>
{
    Task<List<UserAddress>> GetUserAddressesByUserIdAsync(int userId);

    // Địa chỉ default của 1 user (tracked để có thể cập nhật)
    Task<UserAddress?> GetCurrentDefaultAddressAsync(
        int userId,
        CancellationToken cancellationToken = default);

    // Địa chỉ thuộc về user (tracked); null nếu không tồn tại hoặc không thuộc user
    Task<UserAddress?> GetByIdAndUserIdAsync(
        int addressId,
        int userId,
        CancellationToken cancellationToken = default);

    Task<List<UserAddress>> GetForCheckoutReconcileAsync(List<int> addressIds);
}
