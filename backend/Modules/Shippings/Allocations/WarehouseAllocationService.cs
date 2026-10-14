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
            List<OrderItemDto> items)
    {
        var fullStockPlans =
            await FindWarehousesWithFullStockAsync(items);

        if (fullStockPlans.Any())
            return fullStockPlans;

        var partialStockWarehouses =
            await FindWarehouseWithPartialStockAsync(items);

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
            List<OrderItemDto> items)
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
                    stock.OnHand - stock.ReservedQuantity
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
                            stock.Available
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
            List<OrderItemDto> items)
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

                if (stock == null || stock.Available <= 0)
                    continue;

                orderItemAvailable.Add(
                    new OrderItemAvailable
                    {
                        productVariantId =
                            item.ProductVariantId,

                        AvailableQuantity =
                            stock.Available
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