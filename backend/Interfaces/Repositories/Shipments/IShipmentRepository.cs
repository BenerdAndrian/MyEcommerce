using es;

public interface IShipmentRepository : IBaseRepository<Shipment>
{
   Task<List<Shipment>?> GetByOrderId(int orderId);
}