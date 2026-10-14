using Application.Addresses.DTOs;

public interface IUserAddressService
{
    Task<List<UserAddressResponseDto>> GetMyAddresses();

    Task<List<UserAddressResponseDto>> GetUserAddressesByUserIdAsync(
        int userId);

    Task<UserAddressResponseDto> CreateAsync(
        CreateUserAddressDto dto,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(
        int addressId,
        UpdateUserAddressDto dto,
        CancellationToken cancellationToken = default);

    Task ToggleUserAddressDefaultAsync(int addressId);

    Task DeleteUserAddressByIdAsync(int addressId);

    Task<List<UserAddressChange>> CheckoutReconcile(
        List<UserAddressReconcileInput> inputs);

    // Địa chỉ phải tồn tại và thuộc về user
    Task<UserAddress> ValidateUserAddressAsync(
        int userAddressId,
        int userId);
}
