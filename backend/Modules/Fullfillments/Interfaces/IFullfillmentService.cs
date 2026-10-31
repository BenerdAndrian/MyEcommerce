
public interface IFulfillmentService
{
    Task<List<List<FulfillmentParcel>>>
        IntegrateParcelSpecs(
            List<List<FullFillWarehouse>> fulfillmentPlans);

    // Tính lại status parcel → shipment → warehouse → order (gọi sau packing/webhook).
    // occurredAt = giờ sự kiện của hãng (webhook) làm Order.DeliveredAt; null = bây giờ
    Task RecalculateStatuses(es.Order order, DateTime? occurredAt = null);
}
