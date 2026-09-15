
public interface IFulfillmentService
{
    Task<List<List<FulfillmentParcel>>>
        IntegrateParcelSpecs(
            List<List<FullFillWarehouse>> fulfillmentPlans);
}
