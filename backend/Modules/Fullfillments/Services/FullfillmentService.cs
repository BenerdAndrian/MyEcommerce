
using AutoMapper;
using es;

public class FulfillmentService : IFulfillmentService
{
    private readonly IParcelEstimationService
        _parcelEstimationService;

    private readonly IMapper _mapper;

    public FulfillmentService(
        IParcelEstimationService parcelEstimationService,
        IMapper mapper)
    {
        _parcelEstimationService =
            parcelEstimationService;

        _mapper = mapper;
    }

    

    public async Task<List<List<FulfillmentParcel>>>
        IntegrateParcelSpecs(
            List<List<FullFillWarehouse>> fulfillmentPlans)
    {
        if (fulfillmentPlans == null ||
            fulfillmentPlans.Count == 0)
        {
            return [];
        }

        var result =
            new List<List<FulfillmentParcel>>();

        foreach (var fulfillmentPlan in fulfillmentPlans)
        {
            if (fulfillmentPlan == null ||
                fulfillmentPlan.Count == 0)
            {
                result.Add([]);
                continue;
            }

            var parcelList =
                new List<FulfillmentParcel>();

            foreach (var warehousePlan in fulfillmentPlan)
            {
                if (warehousePlan == null)
                    continue;

                var orderItems =
                    warehousePlan.OrderItemAvailables;

                if (orderItems == null ||
                    orderItems.Count == 0)
                {
                    continue;
                }

                /*
                 * Estimate parcels for the items
                 * fulfilled by this warehouse.
                 */
                var parcels =
                    await _parcelEstimationService
                        .EstimateAsync(orderItems);

                /*
                 * Build fulfillment shipment.
                 */
                var fullfillmentParcels =
                    new FulfillmentParcel
                    {
                        Warehouse =
                            warehousePlan.Warehouse,
                        

                        Items =
                            orderItems,

                        Parcels = parcels.Select(x=> MapToParcelFullfillment(x)).ToList()
                           
                    };

                parcelList.Add(fullfillmentParcels);
            }

            result.Add(parcelList);
        }

        return result;
    }

public 
    private ParcelFullfillment MapToParcelFullfillment(
    EstimateParcel parcel)
{
    return new ParcelFullfillment
    {
        ParcelId = parcel.Id,

        ParcelSpecDto = new ParcelSpecDto
        {
            TotalWeight = parcel.ParcelWeight,
            Height = parcel.ParcelHeight,
            Width = parcel.ParcelWidth,
            Length = parcel.ParcelLength
        },
        Classification = parcel.Classification,
        Status = parcel.ParcelEstimationStatus,
        Items = parcel.OrderItems
            .Select(x => new FulfillmentItem
            {
                ProductVariantId = x.productVariantId,
                Quantity = x.Quantity
            })
            .ToList()
    };
}

//hàm tính lại các status sau khi webhook gửi event mới
private void RecalculateStatuses(Order order)
{
    foreach (var warehouse in order.OrderWarehouses)
    {
        foreach (var shipment in warehouse.Shipments)
        {
            shipment.Status =
                _shipmentStatusCalculator.Calculate(
                    shipment.Parcels);
        }

        warehouse.Status =
            _warehouseStatusCalculator.Calculate(
                warehouse.Shipments);
    }

    order.OrderFulfillmentStatus =
        _orderFulfillmentStatusCalculator.Calculate(
            order.OrderWarehouses);
}

}

