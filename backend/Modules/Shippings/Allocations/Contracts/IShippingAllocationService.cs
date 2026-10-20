
public interface IShippingAllocationService
{
    /// <summary>
    /// Calculates the shipping allocation for the given order items
    /// and delivery address.
    /// 
    /// Flow:
    /// OrderItems
    /// → Warehouse Allocation
    /// → Shipment Classification
    /// → Parcel Specification
    /// → Shipment Construction
    /// → Shipping Rates
    /// → Rate Optimization
    /// </summary>
    Task<List<List<FulfillmentShipments>>>
        CalculateShippingAllocationsAsync(
            List<OrderItemDto> items,
            UserAddress userAddress,
            IReadOnlyDictionary<int, decimal>? insuredUnitValues = null,
            StockCredit? stockCredit = null);
    
    /// <summary>
    /// Recalculates the latest shipping rates for
    /// an existing warehouse and parcel specification.
    /// 
    /// Used when previously calculated shipping rates
    /// need to be refreshed before continuing the flow.
    /// </summary>
    Task<ShippingRateResponse>
        GetAndRecalculateLatestShippingRates(
            UserAddress userAddress,
            Warehouse warehouse,
            List<ParcelSpecDto> parcelSpecs);

    /// <summary>
    /// Builds the fulfillment shipments from order items,
    /// including warehouse allocation, shipment classification
    /// and parcel specification integration.
    /// 
    /// This method does not calculate shipping rates.
    /// </summary>
    Task<List<List<FulfillmentShipments>>>
        AllocatingWarehouses(
            List<OrderItemDto> items,
            UserAddress deliveryAddress);
    
    Task<List<List<FulfillmentShipments>>> FindBestShipmentSolutionAsync(List<List<FulfillmentShipments>> shipments, UserAddress userAddress);
}

