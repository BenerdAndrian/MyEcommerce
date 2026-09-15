public interface IShippingMethodIntegrateCalculation
{
    Task<List<List<FullFillWarehouse>>> ShipmentClassified(List<List<FullFillWarehouse>> warehouseFulfillments,UserAddress userAddress);

}