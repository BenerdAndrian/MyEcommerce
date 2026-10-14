using es;

public class ShippingMethodAvailabilityService
    : IShippingMethodAvailabilityService
{
    private readonly IShipmentMethodRepository _shippingMethodRepository;

    public ShippingMethodAvailabilityService(
        IShipmentMethodRepository shippingMethodRepository)
    {
        _shippingMethodRepository = shippingMethodRepository;
    }

    public async Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<BestWarehouseAllocation> allocations)
    {
        var itemOptions = new Dictionary<int, ItemShippingOptionDto>();

        var shippingMethods = await _shippingMethodRepository.GetAllAsync();

        foreach (var allocation in allocations)
        {
            //key: productA - value: list<các shipment ở cấp shipment>
            var itemShipments =
                BuildItemShipments(
                    allocation.FulfillmentShipments);

            foreach (var itemGroup in itemShipments)
            {
                var productVariantId = itemGroup.Key;
                //list các shipment của product A ở cấp shipment (scope allocation)
                var shipmentList = itemGroup.Value;

                if (!itemOptions.TryGetValue(
                        productVariantId,
                        out var itemOption))
                {
                    itemOption = new ItemShippingOptionDto
                    {
                        //cấp warehouse
                        ProductVariantId = productVariantId,
                        //tính tổng quantity của product A ở một allocation
                        Quantity = shipmentList.Sum(x => x.Quantity),
                        IsSplitShipment = shipmentList.Count > 1,
                        //danh sách các shipment ở cấp shipment (scope allocation)
                        Shipments = shipmentList
                            .Select((x, index) =>
                                new ItemShipmentDto
                                {
                                    WarehouseId = x.WarehouseId,
                                    WarehouseName = x.WarehouseName,
                                    WarehouseAddress = x.WarehouseAddress,
                                    ShipmentNumber = index + 1,
                                    Quantity = x.Quantity,
                                    ShippingResponse = x.ShippingResponse
                                })
                            .ToList()
                    };

                    itemOptions[productVariantId] = itemOption;
                }

            //nếu 2 product X cùng nằm chung 1 allocation -> cùng method -> trả về tổng rates với 1 method shipping đó
            //nếu 2 product nằm 2 allocation khác nhau -> trả về 2 model có cùng product id
                var shippingMethodOptions =
                    BuildShippingMethodOptions(
                        productVariantId,
                        shipmentList,
                        allocation.OptimizeType,
                        shippingMethods);

                itemOption.ShippingMethods.AddRange(
                    shippingMethodOptions);
            }
        }

        return itemOptions.Values.ToList();
    }


//nhận vào một allocation, hàm này gom các item,quantity và rates lại ở cấp shipment nhưng scope là một allocation
//(list shipment thì shipment là cấp shipment nhưng bao phủ trên một allocation)
private Dictionary<int, List<ItemShipmentData>>
    BuildItemShipments(
        List<FulfillmentShipments> shipments)
{
    var result =
        new Dictionary<int, List<ItemShipmentData>>();

    foreach (var warehouse in shipments)
    {
        // Các shipment của 1 warehouse
        foreach (var shipment in warehouse.FulfillmentParcels)
        {
            // Các item trong 1 shipment
            var productVariants =
                shipment.Parcels
                    .SelectMany(x => x.Items)
                    .GroupBy(x => x.ProductVariantId)
                    .ToDictionary(
                        x => x.Key,
                        x => x.Sum(i => i.Quantity));

            foreach (var item in productVariants)
            {
                var productVariantId = item.Key;
                var quantity = item.Value;

                if (!result.TryGetValue(
                        productVariantId,
                        out var itemShipmentList))
                {
                    itemShipmentList = [];
                    result[productVariantId] = itemShipmentList;
                }

                // Một item trong một shipment
                itemShipmentList.Add(
                    new ItemShipmentData
                    {
                        WarehouseId =
                            warehouse.FulfillmentParcels[0]
                                .Warehouse.WarehouseID,

                        WarehouseName =
                            warehouse.FulfillmentParcels[0]
                                .Warehouse.WarehouseName,

                        WarehouseAddress = new AddressSnapshot
                        {
                            AddressDetail =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.AddressDetail,

                            StateProvince =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.StateProvince,

                            City =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.City,

                            PostalCode =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.PostalCode,

                            ProvinceId =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.ProvinceId,

                            WardId =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.WardId,

                            CountryId =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.CountryId,

                            Latitude =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.Latitude,

                            Longitude =
                                warehouse.FulfillmentParcels[0]
                                    .Warehouse.Longitude
                        },

                        Quantity = quantity,

                        Shipment = shipment,

                        ShippingResponse =
                            shipment.ShippingReponse
                    });
            }
        }
    }

    return result;
}
    //lấy các shipment cấp shipment (scope allocation) chuyển đổi sang -> các shipment cấp warehouse (scope allocation)
    private static List<ItemShippingMethodDto>
        BuildShippingMethodOptions(
            int productVariantId,
            List<ItemShipmentData> shipments,
            ShippingOptimizationType optimizationType,
            List<ShippingMethod> shippingMethods)
    {
        var method =
            optimizationType switch
            {
                ShippingOptimizationType.Economical
                    => ShippingMethodType.Economy,

                ShippingOptimizationType.Fastest
                    => ShippingMethodType.Fastest,

                _ => ShippingMethodType.NotClassiFied
            };

        var IsdefaultMethod = shippingMethods.FirstOrDefault(x => x.ShipmentMethodType == method)?.IsDefault ?? false;
        //phần này là đang kiểm tra xem shipping method X có tồn tại mở các warehouse với item đó ko, nếu chỉ 1 cái ko => method ko khả dụng
        foreach (var shipment in shipments)
        {
            //với method x -> ta chọn allocation kiểu X mà mỗi shipment lấy rates là kiểu X
            var rate =
                shipment.ShippingResponse.Rates
                    .FirstOrDefault(
                        x => x.Method == method);
            
            //ví dụ: nếu allocation theo tiết kiệm nhưng lại có shipment của item đó ko có rate tiết kiệm -> ko có (thường ko có vụ này vì xử lý nghiệp vụ đã gán mác cho các rates ở tối ưu rates rồi)
            if (rate == null)
                return [];

          
        }

        var shipmentRates = shipments
            .Select(shipment => (
                Shipment: shipment,
                Rate: shipment.ShippingResponse.Rates
                    .FirstOrDefault(
                        x => x.Method == method)))
            .Where(x => x.Rate != null)
            .ToList();

        if (shipmentRates.Count != shipments.Count)
            return [];

        var rates = shipmentRates.Select(x => x.Rate!).ToList();

        // Rate là phí cả shipment: item chỉ trả phần của nó trong mỗi shipment chứa nó
        var itemFee = shipmentRates.Sum(x =>
            ShipmentFeeAllocation.Allocate(x.Shipment.Shipment, x.Rate!)
                .GetValueOrDefault(productVariantId));

        return
        [
            new ItemShippingMethodDto
            {
                Method = method,

                TotalShippingFee = itemFee,

                Currency = rates[0].Currency,

                MaxDeliveryDays =
                    rates.Max(x => x.DeliveryDays),

                // Ước tính ngày giao từ số ngày giao lâu nhất của các shipment
                DeliveryDate =
                    rates.Any(x => x.DeliveryDays.HasValue)
                        ? DateTime.UtcNow.Date.AddDays(rates.Max(x => x.DeliveryDays ?? 0))
                        : null,

                DeliveryDateGuaranteed =
                    rates.All(
                        x => x.DeliveryDateGuaranteed),
                IsSelected = IsdefaultMethod
            }
        ];
    }


    private class ItemShipmentData
    {
        public int WarehouseId{set;get;}
        public string WarehouseName{set;get;}=null!;
        public AddressSnapshot WarehouseAddress{set;get;} = null!;
        public int Quantity { get; set; }

        public FulfillmentParcel Shipment { get; set; } = null!;

        public ShippingRateResponse ShippingResponse
        {
            get;
            set;
        }
    }
}