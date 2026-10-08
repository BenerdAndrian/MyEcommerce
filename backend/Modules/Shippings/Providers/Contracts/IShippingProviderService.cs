public interface IShippingProviderService
{
    Task<List<ShipmentProviderResponseDto>>
        GetAllShippingProvidersAsync();

    Task UpdateShippingProviderActiveAsync(
        int shippingProviderId);

    Task UpdateShippingProviderDeActiveAsync(
        int shippingProviderId);
}