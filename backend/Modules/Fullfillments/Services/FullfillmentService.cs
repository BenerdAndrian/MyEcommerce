
using AutoMapper;
using es;

public class FulfillmentService : IFulfillmentService
{
    private readonly IParcelEstimationService
        _parcelEstimationService;

    private readonly IMapper _mapper;

    // Calculator không có state → dùng instance riêng
    private readonly ShipmentStatusCalculator _shipmentStatusCalculator = new();
    private readonly OrderWarehouseStatusCalculator _warehouseStatusCalculator = new();
    private readonly OrderFulfillmentStatusCalculator _orderFulfillmentStatusCalculator = new();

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
        Items = parcel.EstimatedItems
            .Select(x => new FulfillmentItem
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity,
                UnitWeight = x.UnitWeight
            })
            .ToList()
    };
}

//hàm tính lại các status sau khi webhook gửi event mới (parcel → shipment → warehouse → order)
public Task RecalculateStatuses(Order order, DateTime? occurredAt = null)
{
    foreach (var warehouse in order.OrderWarehouses)
    {
        foreach (var shipment in warehouse.Shipments)
        {
            // Shipment rỗng (vừa tạo khi đóng gói) vẫn đang Packing;
            // calculator yêu cầu ít nhất 1 parcel
            if (shipment.Parcels.Count == 0)
            {
                shipment.Status = OrderWarehouseShipmentStatus.Packing;
                continue;
            }

            shipment.Status =
                _shipmentStatusCalculator.Calculate(
                    shipment.Parcels.ToList());
        }

        // Shipment after-sale (trả/đổi/gửi lại) có vòng đời riêng: không tính vào trạng thái giao của đơn
        var outbound = warehouse.Shipments
            .Where(x => x.AftersaleId == null)
            .ToList();

        if (outbound.Count > 0)
        {
            warehouse.Status =
                _warehouseStatusCalculator.Calculate(outbound);
        }
    }

    // Kho chỉ có shipment after-sale (kho nhận hàng trả/gửi hàng đổi) không thuộc phần giao của đơn
    var fulfillmentWarehouses = order.OrderWarehouses
        .Where(x => x.Shipments.Any(s => s.AftersaleId == null))
        .ToList();

    if (fulfillmentWarehouses.Count == 0)
        return Task.CompletedTask;

    var computed =
        _orderFulfillmentStatusCalculator.Calculate(
            fulfillmentWarehouses);

    order.OrderFulfillmentStatus =
        OrderCompletionRules.ResolveRecalculated(
            order,
            computed,
            occurredAt ?? DateTime.UtcNow);

    return Task.CompletedTask;
}

}

