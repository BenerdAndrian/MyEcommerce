public class OrderFulfillmentStatusCalculator
{
    public OrderFulfillmentStatus Calculate(
        IReadOnlyCollection<OrderWarehouse> warehouses)
    {
        if (warehouses == null || warehouses.Count == 0)
        {
            throw new ArgumentException(
                "Order must contain at least one warehouse.",
                nameof(warehouses));
        }

        var statuses = warehouses
            .Select(x => x.Status)
            .ToList();


        // ============================================================
        // 1. CANCELLED
        // ============================================================

        if (statuses.All(
            x => x == OrderWarehouseStatus.Cancelled))
        {
            return OrderFulfillmentStatus.Cancelled;
        }

        if (statuses.Any(
            x =>
                x == OrderWarehouseStatus.Cancelled ||
                x == OrderWarehouseStatus.PartiallyCancelled))
        {
            return OrderFulfillmentStatus.PartiallyCancelled;
        }


        // ============================================================
        // 2. RETURNED
        // ============================================================

        if (statuses.All(
            x => x == OrderWarehouseStatus.Returned))
        {
            return OrderFulfillmentStatus.Returned;
        }

        if (statuses.Any(
            x =>
                x == OrderWarehouseStatus.Returned ||
                x == OrderWarehouseStatus.PartiallyReturned))
        {
            return OrderFulfillmentStatus.PartiallyReturned;
        }


        // ============================================================
        // 2b. DELIVERY FAILED
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseStatus.DeliveryFailed))
        {
            return OrderFulfillmentStatus.DeliveryFailed;
        }


        // ============================================================
        // 3. DELIVERED
        // ============================================================

        if (statuses.All(
            x => x == OrderWarehouseStatus.Delivered))
        {
            // Carrier giao xong chưa phải Completed: CustomerReceived/Completed do
            // OrderCompletionRules quyết định (khách xác nhận / mọi item đã chốt)
            return OrderFulfillmentStatus.Delivered;
        }

        if (statuses.Any(
            x =>
                x == OrderWarehouseStatus.Delivered ||
                x == OrderWarehouseStatus.PartiallyDelivered))
        {
            return OrderFulfillmentStatus.PartiallyDelivered;
        }


        // ============================================================
        // 4. OUT FOR DELIVERY
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseStatus.OutForDelivery))
        {
            return OrderFulfillmentStatus.OutForDelivery;
        }


        // ============================================================
        // 5. IN TRANSIT
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseStatus.InTransit))
        {
            return OrderFulfillmentStatus.InTransit;
        }


        // ============================================================
        // 6. LABEL PURCHASED
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseStatus.LabelPurchased))
        {
            return OrderFulfillmentStatus.LabelPurchased;
        }


        // ============================================================
        // 7. PACKING CONFIRMED
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseStatus.PackingConfirmed))
        {
            return OrderFulfillmentStatus.PackingConfirmed;
        }


        // ============================================================
        // 8. PACKING
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseStatus.Packing))
        {
            return OrderFulfillmentStatus.Packing;
        }


        return OrderFulfillmentStatus.Packing;
    }
}