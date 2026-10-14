
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IOrderWarehouseShipmentParcelProviderRepository
    : IBaseRepository<OrderWarehouseShipmentParcelProvider>
{
    Task<OrderWarehouseShipmentParcelProvider?>
        GetByShipmentProviderIdAndParcelIdAsync(
            int orderWarehouseShipmentProviderId,
            int orderWarehouseShipmentParcelId);

    Task<List<OrderWarehouseShipmentParcelProvider>>
        GetByShipmentProviderIdAsync(
            int orderWarehouseShipmentProviderId);

    Task<OrderWarehouseShipmentParcelProvider?>
        GetByExternalShipmentIdAsync(
            string externalShipmentId);

    // Theo mã tracking của carrier, kèm Parcel(+ParcelItems) và
    // OrderWarehouseShipment(+OrderWarehouse), có tracking
    Task<OrderWarehouseShipmentParcelProvider?>
        GetByTrackingNumberAsync(
            string trackingNumber);
}