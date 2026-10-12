using Application.Addresses.DTOs;


   public interface IUserAddressService
{
    Task<List<UserAddressResponseDto>> GetMyAddresses();

    Task<List<UserAddressResponseDto>> GetUserAddressesByUserIdAsync(
        int userId);

    Task<UserAddressResponseDto> AddUserAddressAsync(
        CreateUserAddressDto dto);

    Task ToggleUserAddressDefaultAsync(int addressId);

    Task UpdateUserAddressByIdAsync(
        int addressId,
        UpdateUserAddressDto dto);

    Task DeleteUserAddressByIdAsync(int addressId);

    Task<AddressGeocodingPreviewDto> PreviewAsync(
        PreviewAddressDto dto,
        CancellationToken cancellationToken = default);

    Task<List<UserAddressChange>> CheckoutReconcile(
        List<UserAddressReconcileInput> inputs);

   
    Task<UserAddress> ValidateUserAddressAsync(
    int userAddressId,
    int userId);
       
}
