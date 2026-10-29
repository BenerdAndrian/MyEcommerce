using es;

// s15v 1d-online (design/online-line-config.md): phân bổ kho / kiện được tính theo VARIANT (tổng số lượng các dòng cùng món); khi gắn
// vào đơn, phần của mỗi variant được chia cho các dòng đơn của nó — lấp lần lượt theo thứ tự dòng, kho theo thứ tự Id. Một kho-variant
// trải trên nhiều dòng → tách OrderWarehouseItem (phí ship của item chia theo số lượng) và tách ParcelItem trong cùng kiện.
// Một dòng / variant: chỉ gắn OrderItemId như trước.
internal static class FulfillmentLineSplitter
{
    public static void Assign(IEnumerable<OrderWarehouse> warehouses, IReadOnlyList<(ParcelItem Item, Parcel Parcel)> parcelItems,
        IEnumerable<OrderItem> orderItems, string currency)
    {
        var queues = orderItems.Where(x => !x.IsFreeLine).GroupBy(x => x.ProductVariantID)
            .ToDictionary(g => g.Key, g => g.Select(x => new Slot(x)).ToList());
        foreach (var warehouse in warehouses.OrderBy(x => x.WarehouseId))
            foreach (var warehouseItem in warehouse.Items.Where(x => x.Type == OrderWarehouseItemType.Product).ToList())
            {
                var portions = Take(queues, warehouseItem.ProductVariantId, warehouseItem.Quantity);
                var targets = new List<OrderWarehouseItem> { warehouseItem };
                for (var i = 1; i < portions.Count; i++)
                {
                    var clone = Clone(warehouseItem);
                    warehouse.Items.Add(clone);
                    targets.Add(clone);
                }
                if (portions.Count > 1)
                {
                    var weights = portions.Select((p, i) => (i, (decimal)p.Quantity)).ToList();
                    var fees = MoneyAllocator.Allocate(warehouseItem.CheckoutShippingFee, weights, currency);
                    var discounts = MoneyAllocator.Allocate(warehouseItem.CheckoutShippingDiscount, weights, currency);
                    for (var i = 0; i < portions.Count; i++)
                        (targets[i].Quantity, targets[i].CheckoutShippingFee, targets[i].CheckoutShippingDiscount) = (portions[i].Quantity, fees[i], discounts[i]);
                }
                for (var i = 0; i < portions.Count; i++)
                    targets[i].OrderItemId = portions[i].Line.Id;

                // Kiện: chia đúng như phần của item kho (lấp lần lượt), tách parcel item khi một dòng hết giữa chừng
                var index = 0;
                var left = portions[0].Quantity;
                foreach (var (parcelItem, parcel) in parcelItems.Where(x => x.Item.OrderWarehouseItem == warehouseItem).ToList())
                {
                    var current = parcelItem;
                    var remaining = parcelItem.Quantity;
                    while (true)
                    {
                        while (left == 0)
                            left = portions[++index].Quantity;
                        var take = Math.Min(remaining, left);
                        (current.Quantity, current.OrderWarehouseItem, current.OrderItemId) = (take, targets[index], portions[index].Line.Id);
                        left -= take;
                        remaining -= take;
                        if (remaining == 0)
                            break;
                        current = new ParcelItem { ProductVariantId = parcelItem.ProductVariantId };
                        parcel.ParcelItems.Add(current);
                    }
                }
            }
        if (queues.Values.SelectMany(x => x).FirstOrDefault(x => x.Left > 0) is { } unassigned)
            throw new InvalidOperationException($"Dòng đơn {unassigned.Line.ProductVariantID} chưa được phân bổ đủ ({unassigned.Left}).");
    }

    private sealed class Slot(OrderItem line)
    {
        public OrderItem Line { get; } = line;
        public int Left { get; set; } = line.Quantity;
    }

    private static List<(OrderItem Line, int Quantity)> Take(Dictionary<int, List<Slot>> queues, int variantId, int quantity)
    {
        var result = new List<(OrderItem, int)>();
        foreach (var slot in queues.GetValueOrDefault(variantId) ?? [])
        {
            if (quantity == 0)
                break;
            var take = Math.Min(quantity, slot.Left);
            if (take == 0)
                continue;
            slot.Left -= take;
            quantity -= take;
            result.Add((slot.Line, take));
        }
        return quantity == 0 && result.Count > 0
            ? result
            : throw new InvalidOperationException($"Phân bổ variant {variantId} vượt số lượng các dòng đơn.");
    }

    private static OrderWarehouseItem Clone(OrderWarehouseItem source) => new()
    {
        ProductVariantId = source.ProductVariantId,
        Type = source.Type,
        CheckoutShippingType = source.CheckoutShippingType,
        CheckoutShippingRatePerUnit = source.CheckoutShippingRatePerUnit,
        CheckoutShippingData = new CheckoutShippingData
        {
            ShippingMethod = source.CheckoutShippingData.ShippingMethod,
            ShippingCarrier = source.CheckoutShippingData.ShippingCarrier,
            DeliveryDays = source.CheckoutShippingData.DeliveryDays
        }
    };
}
