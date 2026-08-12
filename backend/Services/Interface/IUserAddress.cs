public interface IUserAddressService
{
   Task<List<UserAddressResponseDto>> GetUserAddresses();
   Task<UserAddressResponseDto> AddUserAddressAsync(CreateUserAddressDto dto);
   Task ToggleUserAddressDefaultAsync(int addressId);
   Task UpdateUserAddressByIdAsync(int addressId,UpdateUserAddressDto dto);
   Task DeleteUserAddressByIdAsync(int addressId);
}