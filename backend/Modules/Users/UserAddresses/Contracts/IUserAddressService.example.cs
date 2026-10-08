using Application.Addresses.DTOs;

public interface IUserAddressService
{
    Task<AddressGeocodingPreviewDto> PreviewAsync(
        PreviewAddressDto dto,
        CancellationToken cancellationToken = default);

    Task<UserAddressResponseDto> CreateAsync(
        CreateUserAddressDto dto,
        CancellationToken cancellationToken = default);

    Task<UserAddressResponseDto> UpdateAsync(
        int id,
        UpdateUserAddressDto dto,
        CancellationToken cancellationToken = default);
}
