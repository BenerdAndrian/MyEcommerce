
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IOrderWarehouseShipmentParcelProviderRepository
    : IBaseRepository<OrderWarehouseShipmentParcelProvider>
{
    // Theo mã tracking của carrier, kèm Parcel(+ParcelItems) và
    // OrderWarehouseShipment(+OrderWarehouse), có tracking
    Task<OrderWarehouseShipmentParcelProvider?>
        GetByTrackingNumberAsync(
            string trackingNumber);
}