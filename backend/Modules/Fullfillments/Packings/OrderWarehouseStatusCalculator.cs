public class OrderWarehouseStatusCalculator
{
    public OrderWarehouseStatus Calculate(
        IReadOnlyCollection<OrderWarehouseShipment> shipments)
    {
        if (shipments == null || shipments.Count == 0)
        {
            throw new ArgumentException(
                "Order warehouse must contain at least one shipment.",
                nameof(shipments));
        }

        var statuses = shipments
            .Select(x => x.Status)
            .ToList();


        // ============================================================
        // 1. CANCELLED
        // ============================================================

        if (statuses.All(
            x => x == OrderWarehouseShipmentStatus.Cancelled))
        {
            return OrderWarehouseStatus.Cancelled;
        }

        if (statuses.Any(
            x =>
                x == OrderWarehouseShipmentStatus.Cancelled ||
                x == OrderWarehouseShipmentStatus.PartiallyCancelled))
        {
            return OrderWarehouseStatus.PartiallyCancelled;
        }


        // ============================================================
        // 2. RETURNED
        // ============================================================

        if (statuses.All(
            x => x == OrderWarehouseShipmentStatus.Returned))
        {
            return OrderWarehouseStatus.Returned;
        }

        if (statuses.Any(
            x =>
                x == OrderWarehouseShipmentStatus.Returned ||
                x == OrderWarehouseShipmentStatus.PartiallyReturned))
        {
            return OrderWarehouseStatus.PartiallyReturned;
        }


        // ============================================================
        // 2b. DELIVERY FAILED — cần shop xử lý (giao lại / nhận hàng hoàn), không được rơi về Packing
        // ============================================================

        if (statuses.Any(
            x =>
                x == OrderWarehouseShipmentStatus.DeliveryFailed ||
                x == OrderWarehouseShipmentStatus.PartiallyFailed))
        {
            return OrderWarehouseStatus.DeliveryFailed;
        }


        // ============================================================
        // 3. DELIVERED
        // ============================================================

        if (statuses.All(
            x => x == OrderWarehouseShipmentStatus.Delivered))
        {
            return OrderWarehouseStatus.Delivered;
        }

        if (statuses.Any(
            x =>
                x == OrderWarehouseShipmentStatus.Delivered ||
                x == OrderWarehouseShipmentStatus.PartiallyDelivered))
        {
            return OrderWarehouseStatus.PartiallyDelivered;
        }


        // ============================================================
        // 4. OUT FOR DELIVERY
        //
        // Chỉ cần 1 shipment OutForDelivery.
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseShipmentStatus.OutForDelivery))
        {
            return OrderWarehouseStatus.OutForDelivery;
        }


        // ============================================================
        // 5. IN TRANSIT
        //
        // Nếu bất kỳ shipment nào đã InTransit,
        // không được lùi về LabelPurchased.
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseShipmentStatus.InTransit))
        {
            return OrderWarehouseStatus.InTransit;
        }


        // ============================================================
        // 6. LABEL PURCHASED
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseShipmentStatus.LabelPurchased))
        {
            return OrderWarehouseStatus.LabelPurchased;
        }


        // ============================================================
        // 7. PACKING CONFIRMED
        // ============================================================

        if (statuses.Any(
            x => x == OrderWarehouseShipmentStatus.PackingConfirmed))
        {
            return OrderWarehouseStatus.PackingConfirmed;
        }


        // ============================================================
        // 8. PACKING
        // ============================================================

        return OrderWarehouseStatus.Packing;
    }
}