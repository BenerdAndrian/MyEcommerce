public interface IAfterSaleShipmentRepository
    : IBaseRepository<AfterSaleShipment>
{
    Task<List<AfterSaleShipment>> GetByAfterSaleIdAsync(
        int afterSaleId,
        CancellationToken cancellationToken = default);

    Task<List<AfterSaleShipment>> GetByOrderWarehouseShipmentIdAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken = default);

    Task<List<AfterSaleShipment>> GetDeliveryShipmentsByAfterSaleIdAsync(
    int afterSaleId);
}