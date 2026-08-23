using ef;

public class ShipmentTrackingEventsRepository : BaseRepository<ShipmentTrackingEvent>, IShipmentTrackingEventsRepository
{
    public ShipmentTrackingEventsRepository(StoreDbContext context) : base(context){}
}