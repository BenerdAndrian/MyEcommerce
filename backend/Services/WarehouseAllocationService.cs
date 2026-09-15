using CloudinaryDotNet;
using es;
using Microsoft.VisualBasic;

public class WarehouseAllocationService : IWarehouseAllocationService
{
    private readonly IStockRepository _stockRepository;
    private readonly IShippingService _shippingService;
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    public WarehouseAllocationService(IStockRepository stockRepository,
    IShippingService shippingService,
    IShipmentMethodRepository shipmentMethodRepository)
    {
        _stockRepository = stockRepository;
        _shippingService = shippingService;
        _shipmentMethodRepository = shipmentMethodRepository;

    }
    //hàm tìm warehouse đủ toàn bộ(lý tưởng)
    public async Task<List<List<FullFillWarehouse>>> FindWarehousesWithFullStockAsync(List<OrderItemDto> Items)
    {
        var itemIds = Items.Select(x => x.ProductVariantId).Distinct().ToList();
        var stocks = await _stockRepository.GetAllProductVariantStocks(itemIds);
        var AvailableWarehouseId = new List<int>();
        var orderItemAvailables = new List<OrderItemAvailable>();
        var availalbleWarehouses = new List<FullFillWarehouse>();
        var FullFillWarehouseList = new List<List<FullFillWarehouse>>();
        foreach (var warehouseStock in stocks.GroupBy(x => x.WarehouseID))
        {
            var isAvailable = true;
            var orderItemAvailable = new OrderItemAvailable { };
            foreach (var item in Items)
            {
                var stock = warehouseStock.FirstOrDefault(x => x.ProductVariantID == item.ProductVariantId);
                if (stock == null || stock.OnHand - stock.ReservedQuantity < item.Quantity) { isAvailable = false; break; }
                orderItemAvailables.Add(new OrderItemAvailable
                {
                    productVariantId = item.ProductVariantId,
                    Quantity = item.Quantity
                });
            }

            if (isAvailable)
            {
                var warehouse = await _warehouseRepository.GetByWarehouseId(warehouseStock.Key);
                availalbleWarehouses.Add(new FullFillWarehouse
                {
                    Warehouse = warehouse,
                    OrderItemAvailables = orderItemAvailables
                });
                FullFillWarehouseList.Add(availalbleWarehouses);
                AvailableWarehouseId.Add(warehouseStock.Key);
            }
           

        }
        return FullFillWarehouseList;
    }

    //hàm tìm các warehouse có đủ 1 phần
    public async Task<List<FullFillWarehouse>> FindWarehouseWithPartialStockAsync(List<OrderItemDto> Items)
    {
        var itemIds = Items.Select(x => x.productVariantId).Distinct().ToList();
        var stocks = await _stockRepository.GetAllProductVariantStocks(itemIds);
        var availalbleWarehouses = new List<FullFillWarehouse>();
        foreach (var warehouseStock in stocks.GroupBy(x => x.WarehouseID))
        {
            var orderItemAvailable = new List<OrderItemAvailable>();
            var isAvailable = false;
            foreach (var item in Items)
            {
                var stock = warehouseStock.FirstOrDefault(x => x.ProductVariantID == item.productVariantId);
                if (stock?.Available > 0)
                {
                    isAvailable = true;
                    orderItemAvailable.Add(new OrderItemAvailable
                    {
                        productVariantId = item.productVariantId,
                        AvailableQuantity = stock.Available
                    });
                }
            }
            if (isAvailable) availalbleWarehouses.Add(new FullFillWarehouse
            {
                WarehouseId = warehouseStock.Key,
                OrderItemAvailables = orderItemAvailable
            });

        }
        return availalbleWarehouses;
    }
    //DFS + backtracking : nhóm các tổ hợp
    public List<List<FullFillWarehouse>> WarehouseGrouping(
      int startIndex,
      List<FullFillWarehouse> warehouses,
      List<FullFillWarehouse> currentGroup)
    {
        var result = new List<List<FullFillWarehouse>>();

        for (int i = startIndex; i < warehouses.Count; i++)
        {
            var newGroup = new List<FullFillWarehouse>(currentGroup);
            newGroup.Add(warehouses[i]);

            result.Add(newGroup);

            var childResult = WarehouseGrouping(
                i + 1,
                warehouses,
                newGroup
            );

            result.AddRange(childResult);
        }

        return result;
    }

    //get list of warehouse group that satisfy order item quantity
    public List<List<FullFillWarehouse>> partialStockWarehouseGroup(List<FullFillWarehouse> partialFullFillWarehouses, List<OrderItemDto> items)
    {
        var fullfillGroup = new List<FullFillWarehouse>();
        var fullfillGroupList = WarehouseGrouping(0, partialFullFillWarehouses, fullfillGroup);
        var remaining = items;
        var orderItemDictionary = items.ToDictionary(x => x.productVariantId, y => y.Quantity);
        var productVariantIdList = items.Select(x => x.productVariantId).Distinct().ToList();
        var PartialFullFillWarehouseList = new List<List<FullFillWarehouse>>();
        foreach (var warehouseGroup in fullfillGroupList)
        {
            foreach (var warehouse in warehouseGroup)
            {
                var warehouseItemDict = warehouse.OrderItemAvailables.ToDictionary(x => x.productVariantId, y => y.AvailableQuantity);
                var ware = warehouse.OrderItemAvailables;
                remaining.ForEach(x =>
                {
                    x.Quantity = orderItemDictionary[x.productVariantId] - Math.Min(orderItemDictionary[x.productVariantId], warehouseItemDict[x.productVariantId]);
                });
                var end = remaining.Any(x => x.Quantity > 0);
                if (!end)
                {
                    PartialFullFillWarehouseList.Add(warehouseGroup);
                    break;
                }
            }
        }
        return PartialFullFillWarehouseList;
    }
    //hàm tính toán và đưa ra các plan candidate 

    public async Task<List<List<FullFillWarehouse>>> GenerateFullfillmentPlanAsync(List<OrderItemDto> items)
    {
        var fullfillmentPlan = await FindWarehousesWithFullStockAsync(items);
        if (!fullfillmentPlan.Any())
        {
            var partialStockWarehouses = await FindWarehouseWithPartialStockAsync(items);
            if (!partialStockWarehouses.Any()) throw new BadRequestException("Hiện số lượng hàng trong kho chưa thể đáp ứng với order của bạn.");
            fullfillmentPlan = partialStockWarehouseGroup(partialStockWarehouses, items);
            //lấy số lượng các group thôi vì lấy nhiều gửi easy post dễ bị coi là spam/vượt rate limit
            fullfillmentPlan = GetShipmentSplitCandidates(fullfillmentPlan, 3, 5);
        }

        return fullfillmentPlan;
    }
    //lọc bớt số shipment đc phép chia
    private List<List<FullFillWarehouse>> GetShipmentSplitCandidates(
     List<List<FullFillWarehouse>> fulfillmentPlans,
     int preferredShipmentSplits,
     int maximumShipmentSplits)
    {
        var preferredPlans = fulfillmentPlans
            .Where(x => x.Count <= preferredShipmentSplits)
            .ToList();

        if (preferredPlans.Count > 0)
            return preferredPlans;

        var fallbackPlans = fulfillmentPlans
            .Where(x => x.Count <= maximumShipmentSplits)
            .ToList();

        if (fallbackPlans.Count > 0)
            return fallbackPlans;

        else return fulfillmentPlans;
    }

}