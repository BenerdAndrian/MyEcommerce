public class ShipmentStatusCalculator
{
    public OrderWarehouseShipmentStatus Calculate(
        IReadOnlyCollection<Parcel> parcels)
    {
        if (parcels == null || parcels.Count == 0)
        {
            throw new ArgumentException(
                "Shipment must contain at least one parcel.",
                nameof(parcels));
        }

        var statuses = parcels
            .Select(x => x.Status)
            .ToList();


        // ============================================================
        // 1. CANCELLED
        // ============================================================

        if (statuses.All(x => x == ParcelStatus.Cancelled))
        {
            return OrderWarehouseShipmentStatus.Cancelled;
        }

        if (statuses.Any(x => x == ParcelStatus.Cancelled))
        {
            return OrderWarehouseShipmentStatus.PartiallyCancelled;
        }


        // ============================================================
        // 2. RETURNED
        // ============================================================

        if (statuses.All(x => x == ParcelStatus.Returned))
        {
            return OrderWarehouseShipmentStatus.Returned;
        }

        if (statuses.Any(x => x == ParcelStatus.Returned))
        {
            return OrderWarehouseShipmentStatus.PartiallyReturned;
        }


        // ============================================================
        // 3. DELIVERY FAILED
        // ============================================================

        if (statuses.All(x => x == ParcelStatus.DeliveryFailed))
        {
            return OrderWarehouseShipmentStatus.DeliveryFailed;
        }

        if (statuses.Any(x => x == ParcelStatus.DeliveryFailed))
        {
            return OrderWarehouseShipmentStatus.PartiallyFailed;
        }


        // ============================================================
        // 4. DELIVERED
        // ============================================================

        // Tất cả parcel đã delivered
        if (statuses.All(x => x == ParcelStatus.Delivered))
        {
            return OrderWarehouseShipmentStatus.Delivered;
        }

        // Có delivered nhưng vẫn còn parcel chưa delivered
        if (statuses.Any(x => x == ParcelStatus.Delivered))
        {
            return OrderWarehouseShipmentStatus.PartiallyDelivered;
        }


        // ============================================================
        // 5. OUT FOR DELIVERY
        //
        // Chỉ cần 1 parcel đang giao
        // và chưa có Delivered ở trên.
        // ============================================================

        if (statuses.Any(x => x == ParcelStatus.OutForDelivery))
        {
            return OrderWarehouseShipmentStatus.OutForDelivery;
        }


        // ============================================================
        // 6. IN TRANSIT
        //
        // Quan trọng:
        //
        // A = InTransit
        // B = LabelPurchased
        //
        // => Shipment = InTransit
        //
        // Không được để status "lùi" về LabelPurchased.
        // ============================================================

        if (statuses.Any(x => x == ParcelStatus.InTransit))
        {
            return OrderWarehouseShipmentStatus.InTransit;
        }


        // ============================================================
        // 7. LABEL PURCHASED
        // ============================================================

        if (statuses.Any(x => x == ParcelStatus.LabelPurchased))
        {
            return OrderWarehouseShipmentStatus.LabelPurchased;
        }


        // ============================================================
        // 8. PACKING CONFIRMED
        // ============================================================

        if (statuses.Any(x => x == ParcelStatus.PackingConfirmed))
        {
            return OrderWarehouseShipmentStatus.PackingConfirmed;
        }


        // ============================================================
        // 9. PACKING
        // ============================================================

        return OrderWarehouseShipmentStatus.Packing;
    }
}