public interface IParcelService
{
    Task<ParcelResponseDto> CreateAsync(
        int shipmentId,
        CreateParcelDto dto);

    Task<List<ParcelResponseDto>> GetByShipmentIdAsync(
        int shipmentId);

    Task<ParcelResponseDto> GetByIdAsync(
        int shipmentId,
        int parcelId);
}