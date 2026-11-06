using AutoMapper;

public class WarehouseAllocationService
    : IWarehouseAllocationService
{
    // s15v F&B 1b: tồn bán được (hàng có tồn + số phần còn làm được của món theo kho)
    private readonly ISellableStock _stockRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IWarehouseShippingMethodRepository _warehouseShippingMethods;
    private readonly IMapper _mapper;

    public WarehouseAllocationService(
        ISellableStock stockRepository,
        IWarehouseRepository warehouseRepository,
        IWarehouseShippingMethodRepository warehouseShippingMethods,
        IMapper mapper)
    {
        _warehouseShippingMethods = warehouseShippingMethods;
        _stockRepository = stockRepository;
        _warehouseRepository = warehouseRepository;
        _mapper = mapper;
    }

    private async Task<Dictionary<int, WarehouseResponseDto>> LoadWarehousesAsync(
        IEnumerable<int> warehouseIds)
    {
        var ids = warehouseIds.Distinct().ToList();
        var warehouses =
            await _warehouseRepository.GetByWarehouseIds(ids);

        // s15v SF2: chỉ kho đang hoạt động VÀ nhận đơn online (trước đây kho tắt vẫn được phân bổ).
        // s15v CC1a live: VÀ có ít nhất một phương thức vận chuyển dùng được — trước đây kho không cấu hình vận chuyển
        // (vd. kho cửa hàng chỉ bán tại quầy) vẫn vào phương án, rồi bước phân loại ném 400 làm hỏng MỌI checkout giao
        // hàng của sản phẩm kho đó có tồn, dù kho khác dư hàng. Kho bị loại không có trong dictionary → bỏ qua tồn của nó.
        var shippable = await _warehouseShippingMethods.GetWarehouseIdsWithEligibleMethodsAsync(ids);
        return warehouses
            .Where(x => WarehouseFulfilmentRules.CanShipOnlineOrders(x, shippable))
            .ToDictionary(
            x => x.Id,
            x => _mapper.Map<WarehouseResponseDto>(x));
    }

    public async Task<List<List<FullFillWarehouse>>>
        GenerateFullfillmentPlanAsync(
            List<OrderItemDto> items,
            StockCredit? stockCredit = null)
    {
        stockCredit ??= StockCredit.None;

        var fullStockPlans =
            await FindWarehousesWithFullStockAsync(items, stockCredit);

        if (fullStockPlans.Any())
            return fullStockPlans;

        var (partialStockWarehouses, stockOutsideShippingWarehouses) =
            await FindWarehouseWithPartialStockAsync(items, stockCredit);

        if (!partialStockWarehouses.Any())
        {
            // Còn hàng nhưng chỉ ở kho không giao tận nơi (vd. kho cửa hàng chưa bật vận chuyển): nói rõ lý do,
            // checkout dùng câu này làm lý do khi chuyển sang nhận tại cửa hàng
            throw new BadRequestException(stockOutsideShippingWarehouses
                ? StockOnlyAtNonShippingWarehouseMessage
                : "Hiện số lượng hàng trong kho chưa thể đáp ứng với order của bạn.");
        }

        var fulfillmentPlans =
            WarehouseAllocationAlgorithm
                .FindPartialStockWarehouseGroups(
                    partialStockWarehouses,
                    items);

        if (!fulfillmentPlans.Any())
        {
            throw new BadRequestException(
                "Không tìm được phương án phân bổ kho phù hợp.");
        }

        return WarehouseAllocationAlgorithm
            .GetShipmentSplitCandidates(
                fulfillmentPlans,
                preferredShipmentSplits: 3,
                maximumShipmentSplits: 5);
    }

    private async Task<List<List<FullFillWarehouse>>>
        FindWarehousesWithFullStockAsync(
            List<OrderItemDto> items,
            StockCredit stockCredit)
    {
        var itemIds = items
            .Select(x => x.ProductVariantId)
            .Distinct()
            .ToList();

        var stocks =
            await _stockRepository
                .ForVariantsAsync(itemIds);

        var result =
            new List<List<FullFillWarehouse>>();

        var warehouses =
            await LoadWarehousesAsync(stocks.Select(x => x.WarehouseID));

        foreach (var warehouseStock
            in stocks.GroupBy(x => x.WarehouseID))
        {
            var orderItemAvailables =
                new List<OrderItemAvailable>();

            var isAvailable = true;

            foreach (var item in items)
            {
                var stock =
                    warehouseStock.FirstOrDefault(
                        x => x.ProductVariantID
                            == item.ProductVariantId);

                if (stock == null ||
                    stockCredit.AvailableFor(stock)
                        < item.Quantity)
                {
                    isAvailable = false;
                    break;
                }

                orderItemAvailables.Add(
                    new OrderItemAvailable
                    {
                        productVariantId =
                            item.ProductVariantId,

                        Quantity =
                            item.Quantity,

                        AvailableQuantity =
                            stockCredit.AvailableFor(stock)
                    });
            }

            if (!isAvailable)
                continue;

            if (!warehouses.TryGetValue(warehouseStock.Key, out var warehouse))
                continue;

            result.Add(
                new List<FullFillWarehouse>
                {
                    new FullFillWarehouse
                    {
                        Warehouse = warehouse,
                        OrderItemAvailables =
                            orderItemAvailables
                    }
                });
        }

        return result;
    }

    public const string StockOnlyAtNonShippingWarehouseMessage =
        "Sản phẩm hiện chỉ còn hàng ở kho chưa hỗ trợ giao tận nơi (cửa hàng), nên tạm thời chỉ nhận tại cửa hàng được.";

    private async Task<(List<FullFillWarehouse> Warehouses, bool StockOutsideShippingWarehouses)>
        FindWarehouseWithPartialStockAsync(
            List<OrderItemDto> items,
            StockCredit stockCredit)
    {
        var itemIds = items
            .Select(x => x.ProductVariantId)
            .Distinct()
            .ToList();

        var stocks =
            await _stockRepository
                .ForVariantsAsync(itemIds);

        var result =
            new List<FullFillWarehouse>();

        var warehouses =
            await LoadWarehousesAsync(stocks.Select(x => x.WarehouseID));
        var stockOutsideShippingWarehouses = stocks.Any(x =>
            stockCredit.AvailableFor(x) > 0 && !warehouses.ContainsKey(x.WarehouseID));

        foreach (var warehouseStock
            in stocks.GroupBy(x => x.WarehouseID))
        {
            var orderItemAvailable =
                new List<OrderItemAvailable>();

            foreach (var item in items)
            {
                var stock =
                    warehouseStock.FirstOrDefault(
                        x => x.ProductVariantID
                            == item.ProductVariantId);

                if (stock == null || stockCredit.AvailableFor(stock) <= 0)
                    continue;

                orderItemAvailable.Add(
                    new OrderItemAvailable
                    {
                        productVariantId =
                            item.ProductVariantId,

                        AvailableQuantity =
                            stockCredit.AvailableFor(stock)
                    });
            }

            if (!orderItemAvailable.Any())
                continue;

            if (!warehouses.TryGetValue(warehouseStock.Key, out var warehouse))
                continue;

            result.Add(
                new FullFillWarehouse
                {
                    Warehouse = warehouse,

                    OrderItemAvailables =
                        orderItemAvailable
                });
        }

        return (result, stockOutsideShippingWarehouses);
    }
}