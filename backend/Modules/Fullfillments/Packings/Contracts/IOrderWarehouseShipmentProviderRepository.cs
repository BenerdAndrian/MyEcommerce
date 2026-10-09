
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IOrderWarehouseShipmentProviderRepository
    : IBaseRepository<OrderWarehouseShipmentProvider>
{
    Task<OrderWarehouseShipmentProvider?>
        GetByShipmentIdAndProviderAsync(
            int orderWarehouseShipmentId,
            string provider);

    Task<List<OrderWarehouseShipmentProvider>>
        GetByShipmentIdAsync(
            int orderWarehouseShipmentId);
}