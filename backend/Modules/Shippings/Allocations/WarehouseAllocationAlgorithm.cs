public static class WarehouseAllocationAlgorithm
{
    public static List<List<FullFillWarehouse>>
        FindPartialStockWarehouseGroups(
            List<FullFillWarehouse> warehouses,
            List<OrderItemDto> items)
    {
        var groups =
            GenerateWarehouseGroups(
                0,
                warehouses,
                new List<FullFillWarehouse>());

        var result =
            new List<List<FullFillWarehouse>>();

        foreach (var group in groups)
        {
            if (!CanFulfillOrder(group, items))
                continue;

            var allocated = AssignQuantities(group, items);

            // Group có warehouse không phải giao gì là group thừa
            // (đã có group nhỏ hơn đáp ứng được) -> bỏ.
            if (allocated != null)
                result.Add(allocated);
        }

        return result;
    }

    // Phân bổ số lượng cần giao cho từng warehouse trong group (lần lượt theo thứ tự group).
    // Trả về null nếu có warehouse không được phân bổ sản phẩm nào.
    private static List<FullFillWarehouse>? AssignQuantities(
        List<FullFillWarehouse> warehouseGroup,
        List<OrderItemDto> items)
    {
        var remaining = items
            .GroupBy(x => x.ProductVariantId)
            .ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));

        var result = new List<FullFillWarehouse>();

        foreach (var warehouse in warehouseGroup)
        {
            var allocatedItems = new List<OrderItemAvailable>();

            foreach (var item in warehouse.OrderItemAvailables)
            {
                if (!remaining.TryGetValue(item.productVariantId, out var need) ||
                    need <= 0)
                    continue;

                var take = Math.Min(need, item.AvailableQuantity);

                if (take <= 0)
                    continue;

                remaining[item.productVariantId] = need - take;

                allocatedItems.Add(new OrderItemAvailable
                {
                    ProductId = item.ProductId,
                    productVariantId = item.productVariantId,
                    Quantity = take,
                    AvailableQuantity = item.AvailableQuantity,
                    Classification = item.Classification
                });
            }

            if (allocatedItems.Count == 0)
                return null;

            result.Add(new FullFillWarehouse
            {
                Warehouse = warehouse.Warehouse,
                OrderItemAvailables = allocatedItems
            });
        }

        return result;
    }

//hàm warehouseGrouping đổi tên thành GenerateWarehouseGroups
    private static List<List<FullFillWarehouse>>
        GenerateWarehouseGroups(
            int startIndex,
            List<FullFillWarehouse> warehouses,
            List<FullFillWarehouse> currentGroup)
    {
        var result =
            new List<List<FullFillWarehouse>>();

        for (var i = startIndex;
             i < warehouses.Count;
             i++)
        {
            var newGroup =
                new List<FullFillWarehouse>(
                    currentGroup);

            newGroup.Add(warehouses[i]);

            result.Add(newGroup);

            result.AddRange(
                GenerateWarehouseGroups(
                    i + 1,
                    warehouses,
                    newGroup));
        }

        return result;
    }

    private static bool CanFulfillOrder(
        List<FullFillWarehouse> warehouseGroup,
        List<OrderItemDto> items)
    {
        var fulfilled =
            new Dictionary<int, int>();

        foreach (var warehouse in warehouseGroup)
        {
            foreach (var item
                in warehouse.OrderItemAvailables)
            {
                if (!fulfilled.ContainsKey(
                        item.productVariantId))
                {
                    fulfilled[
                        item.productVariantId] = 0;
                }

                fulfilled[
                    item.productVariantId] +=
                    item.AvailableQuantity;
            }
        }

        return items.All(item =>
            fulfilled.TryGetValue(
                item.ProductVariantId,
                out var available)
            && available >= item.Quantity);
    }

    public static List<List<FullFillWarehouse>>
        GetShipmentSplitCandidates(
            List<List<FullFillWarehouse>> fulfillmentPlans,
            int preferredShipmentSplits,
            int maximumShipmentSplits)
    {
        var preferredPlans =
            fulfillmentPlans
                .Where(x =>
                    x.Count <= preferredShipmentSplits)
                .ToList();

        if (preferredPlans.Any())
            return preferredPlans;

        var fallbackPlans =
            fulfillmentPlans
                .Where(x =>
                    x.Count <= maximumShipmentSplits)
                .ToList();

        if (fallbackPlans.Any())
            return fallbackPlans;

        return fulfillmentPlans;
    }

    //old money function
    // //get list of warehouse group that satisfy order item quantity
    // public List<List<FullFillWarehouse>> partialStockWarehouseGroup(List<FullFillWarehouse> partialFullFillWarehouses, List<OrderItemDto> items)
    // {
    //     var fullfillGroup = new List<FullFillWarehouse>();
    //     var fullfillGroupList = WarehouseGrouping(0, partialFullFillWarehouses, fullfillGroup);
    //     var remaining = items;
    //     var orderItemDictionary = items.ToDictionary(x => x.productVariantId, y => y.Quantity);
    //     var productVariantIdList = items.Select(x => x.productVariantId).Distinct().ToList();
    //     var PartialFullFillWarehouseList = new List<List<FullFillWarehouse>>();
    //     foreach (var warehouseGroup in fullfillGroupList)
    //     {
    //         foreach (var warehouse in warehouseGroup)
    //         {
    //             var warehouseItemDict = warehouse.OrderItemAvailables.ToDictionary(x => x.productVariantId, y => y.AvailableQuantity);
    //             var ware = warehouse.OrderItemAvailables;
    //             remaining.ForEach(x =>
    //             {
    //                 x.Quantity = orderItemDictionary[x.productVariantId] - Math.Min(orderItemDictionary[x.productVariantId], warehouseItemDict[x.productVariantId]);
    //             });
    //             var end = remaining.Any(x => x.Quantity > 0);
    //             if (!end)
    //             {
    //                 PartialFullFillWarehouseList.Add(warehouseGroup);
    //                 break;
    //             }
    //         }
    //     }
    //     return PartialFullFillWarehouseList;
    // }
}