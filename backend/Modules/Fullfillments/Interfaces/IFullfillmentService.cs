
public interface IFulfillmentService
{
    Task<List<List<FulfillmentParcel>>>
        IntegrateParcelSpecs(
            List<List<FullFillWarehouse>> fulfillmentPlans);

    // Tính lại status parcel → shipment → warehouse → order (gọi sau packing/webhook)
    Task RecalculateStatuses(es.Order order);
}
