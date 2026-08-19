using CloudinaryDotNet;
using es;
using Microsoft.VisualBasic;

public class ShippingAllocationService : IShippingAllocationService
{
    private readonly IStockRepository _stockRepository;
    private readonly IShippingService _shippingService;
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    public ShippingAllocationService(IStockRepository stockRepository,
    IShippingService shippingService,
    IShipmentMethodRepository shipmentMethodRepository)
    {
         _stockRepository = stockRepository;
         _shippingService = shippingService;
         _shipmentMethodRepository = shipmentMethodRepository;
 
    }
    //hàm tìm warehouse đủ toàn bộ(lý tưởng)
    public async Task<List<List<PartialFullFillWarehouse>>> FindWarehousesWithFullStockAsync(List<OrderItemDto> Items)
    {
        var itemIds = Items.Select(x => x.productVariantId).Distinct().ToList();
        var stocks = await _stockRepository.GetAllProductVariantStocks(itemIds);
        var AvailableWarehouseId = new List<int>();
        var orderItemAvailables = new List<OrderItemAvailable>();
        var availalbleWarehouses = new List<PartialFullFillWarehouse>();
        var PartialFullFillWarehouseList = new List<List<PartialFullFillWarehouse>>();
        foreach (var warehouseStock in stocks.GroupBy(x => x.WarehouseID))
        {
            var isAvailable = true;
            var orderItemAvailable = new OrderItemAvailable{};
            foreach (var item in Items)
            {
                var stock = warehouseStock.FirstOrDefault(x => x.ProductVariantID == item.productVariantId);
                if (stock == null || stock.OnHand - stock.ReservedQuantity < item.Quantity) { isAvailable = false; break; }
                orderItemAvailable = new OrderItemAvailable
                {
                    productVariantId = item.productVariantId,
                    AvailableQuantity = stock.Available
                };
            }

            if (isAvailable)
            {
                orderItemAvailables.Add(orderItemAvailable);
                availalbleWarehouses.Add(new PartialFullFillWarehouse
                {
                    WarehouseId = warehouseStock.Key,
                     OrderItemAvailables = orderItemAvailables
                });
                PartialFullFillWarehouseList.Add(availalbleWarehouses);
                AvailableWarehouseId.Add(warehouseStock.Key);
            }
            
        }
        return PartialFullFillWarehouseList;
    }
    //hàm tìm các warehouse có đủ 1 phần
    public async Task<List<PartialFullFillWarehouse>> FindWarehouseWithPartialStockAsync(List<OrderItemDto> Items)
    {
        var itemIds = Items.Select(x => x.productVariantId).Distinct().ToList();
        var stocks = await _stockRepository.GetAllProductVariantStocks(itemIds);
        var availalbleWarehouses = new List<PartialFullFillWarehouse>();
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
            if (isAvailable) availalbleWarehouses.Add(new PartialFullFillWarehouse
            {
                WarehouseId = warehouseStock.Key,
                OrderItemAvailables = orderItemAvailable
            });

        }
        return availalbleWarehouses;
    }
    //DFS + backtracking : nhóm các tổ hợp
    private List<List<PartialFullFillWarehouse>> WarehouseGrouping(
      int startIndex,
      List<PartialFullFillWarehouse> warehouses,
      List<PartialFullFillWarehouse> currentGroup)
    {
        var result = new List<List<PartialFullFillWarehouse>>();

        for (int i = startIndex; i < warehouses.Count; i++)
        {
            var newGroup = new List<PartialFullFillWarehouse>(currentGroup);
            newGroup.Add(warehouses[i]);

            if (newGroup.Count > 2)
                continue;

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
    private List<List<PartialFullFillWarehouse>> partialStockWarehouseGroup(List<PartialFullFillWarehouse> partialFullFillWarehouses, List<OrderItemDto> items)
    {
        var fullfillGroup = new List<PartialFullFillWarehouse>();
        var fullfillGroupList = WarehouseGrouping(0, partialFullFillWarehouses, fullfillGroup);
        var remaining = items;
        var orderItemDictionary = items.ToDictionary(x => x.productVariantId, y => y.Quantity);
        var productVariantIdList = items.Select(x => x.productVariantId).Distinct().ToList();
        var PartialFullFillWarehouseList = new List<List<PartialFullFillWarehouse>>();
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

    public async Task<List<List<PartialFullFillWarehouse>>> GenerateFullfillmentPlanAsync(List<OrderItemDto> items)
    {
        var fullfillmentPlan = await FindWarehousesWithFullStockAsync(items);
        if (!fullfillmentPlan.Any())
        {
            var partialStockWarehouses = await FindWarehouseWithPartialStockAsync(items);
            fullfillmentPlan = partialStockWarehouseGroup(partialStockWarehouses, items);
        }

        return fullfillmentPlan;
    }
    
    public async Task AllocatingShipment(List<OrderItemDto> items,int shippingMethodId,string shippingAddress)
    {
        var shippingMethod =await _shipmentMethodRepository.GetByIDAsync(shippingMethodId);
        if(shippingMethod == null) throw new NotFoundException("Không tìm thấy phương thức vận chuyển");
        var fullfillmentPlan = await GenerateFullfillmentPlanAsync(items);
        var shippingRates = _shippingService.GetShippingRatesAsync(fullfillmentPlan,shippingMethod.Name,shippingAddress);
        //return shippingRates;
    }
    //đưa danh sách các plan candidates qua shippingService để request provider lấy shippingrates

    //đưa shippingrates qua ShippingAllocationService để tính toán chọn ra option phù hợp và tốt nhất.

    //=>1 orderItem có thể có nhiều warehouse
}