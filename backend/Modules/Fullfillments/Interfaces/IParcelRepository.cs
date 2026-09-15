public interface IParcelRepository : IBaseRepository<Parcel>
{
    Task<List<Parcel>> GetByShipmentIdAsync(int shipmentId);

    Task<Parcel?> GetByIdWithShipmentAsync(
        int shipmentId,
        int parcelId);
}