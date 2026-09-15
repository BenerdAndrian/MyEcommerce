public interface IShippingMethodIntegrationService
{
    List<List<FullFillWarehouse>> IntegrateDefaultShippingMethods(
        List<List<FullFillWarehouse>> fulfillmentGroups);
}