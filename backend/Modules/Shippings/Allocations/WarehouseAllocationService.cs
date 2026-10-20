using AutoMapper;

public class WarehouseAllocationService
    : IWarehouseAllocationService
{
    private readonly IStockRepository _stockRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IMapper _mapper;

    public WarehouseAllocationService(
        IStockRepository stockRepository,
        IWarehouseRepository warehouseRepository,
        IMapper mapper)
    {
        _stockRepository = stockRepository;
        _warehouseRepository = warehouseRepository;
        _mapper = mapper;
    }

    private async Task<Dictionary<int, WarehouseResponseDto>> LoadWarehousesAsync(
        IEnumerable<int> warehouseIds)
    {
        var warehouses =
            await _warehouseRepository.GetByWarehouseIds(
                warehouseIds.Distinct().ToList());

        return warehouses.ToDictionary(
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

        var partialStockWarehouses =
            await FindWarehouseWithPartialStockAsync(items, stockCredit);

        if (!partialStockWarehouses.Any())
        {
            throw new BadRequestException(
                "Hiện số lượng hàng trong kho chưa thể đáp ứng với order của bạn.");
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
                .GetAllProductVariantStocks(itemIds);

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

    private async Task<List<FullFillWarehouse>>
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
                .GetAllProductVariantStocks(itemIds);

        var result =
            new List<FullFillWarehouse>();

        var warehouses =
            await LoadWarehousesAsync(stocks.Select(x => x.WarehouseID));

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

        return result;
    }
}