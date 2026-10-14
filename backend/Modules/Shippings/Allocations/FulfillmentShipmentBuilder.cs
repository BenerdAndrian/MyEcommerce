// Tách parcel của từng warehouse thành các shipment thực tế:
// parcel Normal và parcel Oversized đi 2 shipment riêng.
public static class FulfillmentShipmentBuilder
{
    public static List<List<FulfillmentShipments>> Build(
        List<List<FulfillmentParcel>> fulfillmentParcels)
    {
        var result =
            new List<List<FulfillmentShipments>>();

        foreach (var fulfillmentGroup in fulfillmentParcels)
        {
            var shipments =
                new List<FulfillmentShipments>();

            foreach (var fulfillmentParcel in fulfillmentGroup)
            {
                AddShipment(
                    shipments,
                    fulfillmentParcel,
                    ParcelClassification.Normal);

                AddShipment(
                    shipments,
                    fulfillmentParcel,
                    ParcelClassification.Oversized);
            }

            result.Add(shipments);
        }

        return result;
    }

    private static void AddShipment(
        List<FulfillmentShipments> shipments,
        FulfillmentParcel fulfillmentParcel,
        ParcelClassification classification)
    {
        var parcels =
            fulfillmentParcel.Parcels
                .Where(x => x.Classification == classification)
                .ToList();

        if (parcels.Count == 0)
            return;

        shipments.Add(
            new FulfillmentShipments
            {
                FulfillmentParcels =
                [
                    new FulfillmentParcel
                    {
                        Warehouse =
                            fulfillmentParcel.Warehouse,

                        // Chỉ những item nằm trong các parcel của shipment này
                        Items =
                            BuildShipmentItems(
                                fulfillmentParcel.Items,
                                parcels),

                        Parcels =
                            parcels
                    }
                ]
            });
    }

    private static List<OrderItemAvailable> BuildShipmentItems(
        List<OrderItemAvailable> warehouseItems,
        List<ParcelFullfillment> parcels)
    {
        var itemMap =
            warehouseItems
                .GroupBy(x => x.productVariantId)
                .ToDictionary(x => x.Key, x => x.First());

        return parcels
            .SelectMany(x => x.Items)
            .GroupBy(x => x.ProductVariantId)
            .Select(group =>
            {
                itemMap.TryGetValue(group.Key, out var source);

                return new OrderItemAvailable
                {
                    ProductId = source?.ProductId ?? 0,
                    productVariantId = group.Key,
                    Quantity = group.Sum(x => x.Quantity),
                    AvailableQuantity = source?.AvailableQuantity ?? 0,
                    Classification = source?.Classification ?? ParcelClassification.Normal
                };
            })
            .ToList();
    }
}
