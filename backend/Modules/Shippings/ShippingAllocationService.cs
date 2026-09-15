public class ShippingAllocationService : IShippingAllocationService
{
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IWarehouseAllocationService _warehouseAllocationService;
    private readonly IFulfillmentService _parcelFulfillmentService;
    private readonly IShippingService _shippingService;
    private readonly IShippingCalculationService _shippingCalculationService;
    private readonly IShippingMethodIntegrateCalculation _shippingMethodIntegrationCalculationService;
    public ShippingAllocationService(
        IShipmentMethodRepository shipmentMethodRepository,
        IWarehouseAllocationService warehouseAllocationService,
        IFulfillmentService packagingSpecService,
        IShippingService shippingService)
    {
        _shipmentMethodRepository = shipmentMethodRepository;
        _warehouseAllocationService = warehouseAllocationService;
        _parcelFulfillmentService = packagingSpecService;
        _shippingService = shippingService;
    }

    private List<List<FulfillmentShipments>> FindBestShipmentSolutionAsync(List<List<FulfillmentShipments>> rates)
    {
        // tối ưu về chi phí : Economy - Tiết kiệm
        var economicalOptimizationShipping = _shippingCalculationService.OptimizeEconomicalShipping(rates);
        // tối ưu về thời gian: time - giao nhanh
        var fastestShipping = _shippingCalculationService.OptimizeSpeedShipping(rates);

        foreach (var warehouseGroup in rates)
        {
            foreach (var warehouse in warehouseGroup)
            {
                foreach (var shipment in warehouse.FulfillmentParcels)
                {
                    shipment.ShippingRates.RemoveAll(
                        rate => rate.Method == ShippingMethodType.NotClassiFied
                    );
                }
            }
        }
     return rates;
    }

    // Đây là orchestrate service, nên nhận/trả DTO hoặc business model
    // thay vì trực tiếp nhận/trả EF Entity.
    public async Task<List<BestWarehouseAllocation>> FindBestShipmentAllocationAsync(
        List<OrderItemDto> items,
        UserAddress userAddress)
    { 
        //warehouse allocations

        var fulfillmentPlan =
            await _warehouseAllocationService
                .GenerateFullfillmentPlanAsync(items);
        // classified shipments
        var classifiedShipments = await _shippingMethodIntegrationCalculationService.ShipmentClassified(fulfillmentPlan,userAddress);

        // Tổng hợp specifications của các fulfillment plan
        var parcelFulfillment =
            await _parcelFulfillmentService
                .IntegrateParcelSpecs(classifiedShipments);

        //chia cac shipment estimated duwa tren danh sach cac parcel da chia
        var shipmentFulfillment = FulfillShipments(parcelFulfillment);
        
        //chuẩn bị dữ liệu cần gửi và gọi shipping provider để lấy rates (gửi single parcel hoặc multiparcel luôn) sau đó gán thẳng vô thuộc tính ShippingRates của từng shipment
        var shippingRates = await _shippingService.GetShippingRatesAsync(
                shipmentFulfillment,
                userAddress);

        //lấy các rates tối ưu nhất với từng shipment và gán vô thuộc tính shippingRates của từng shipment, gán nhãn tối ưu theo từng loại trong thuộc tính shippingRates của từng shipment, các rate ko thuộc loại tối ưu nào (notClassified) thì bị loại bỏ hết
        var fulfillmentShipmentsWithOptimisticRates = FindBestShipmentSolutionAsync(shippingRates);
        
        //Tạo total shippingcost, max deliveryDate,shipping counts chung cho tưng tổ hợp, sau đó tối các tổ hợp theo ship count, giá ship, ngày giao và dán nhãn từng loại
        //kqua trả về 1 danh sách các tổ hợp đc chọn ứng với từng loại tối ưu.
        var bestAllocation = _shippingCalculationService.GetBestAllocation(fulfillmentShipmentsWithOptimisticRates);

        return bestAllocation;
    }
    
    //tách shipment theo normal-oversized parcel
    private List<List<FulfillmentShipments>> FulfillShipments(
     List<List<FulfillmentParcel>> fulfillmentParcels)
    {
        var result = new List<List<FulfillmentShipments>>();

        foreach (var fulfillmentGroup in fulfillmentParcels)
        {
            var shipments = new List<FulfillmentShipments>();

            foreach (var fulfillmentParcel in fulfillmentGroup)
            {
                var oversizedParcels = fulfillmentParcel.Parcels
                    .Where(x => x.Status == ParcelEstimateStatus.Oversized)
                    .ToList();

                var normalParcels = fulfillmentParcel.Parcels
                    .Where(x => x.Status == ParcelEstimateStatus.Normal)
                    .ToList();

                // Normal shipment
                if (normalParcels.Count > 0)
                {
                    shipments.Add(new FulfillmentShipments
                    {
                        FulfillmentParcels =
                        [
                            new FulfillmentParcel
                        {
                            Warehouse = fulfillmentParcel.Warehouse,
                            Items = fulfillmentParcel.Items,
                            Parcels = normalParcels
                        }
                        ]
                    });
                }

                // Oversized shipment
                if (oversizedParcels.Count > 0)
                {
                    shipments.Add(new FulfillmentShipments
                    {
                        FulfillmentParcels =
                        [
                            new FulfillmentParcel
                        {
                            Warehouse = fulfillmentParcel.Warehouse,
                            Items = fulfillmentParcel.Items,
                            Parcels = oversizedParcels
                        }
                        ]
                    });
                }
            }

            result.Add(shipments);
        }

        return result;
    }
}