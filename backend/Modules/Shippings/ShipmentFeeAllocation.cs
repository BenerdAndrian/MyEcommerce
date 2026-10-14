// Rate của provider là phí cho cả shipment, không phải cho từng item.
// Chia phí shipment cho các variant trong đó theo cân nặng đóng gói
// (PackagingSpec.Weight của 1 đơn vị × số lượng, cùng dữ liệu ParcelSpecificationCalculator dùng),
// làm tròn theo tiền tệ bằng largest remainder để tổng các phần = đúng rate.
// Checkout (ShippingMethodAvailabilityService) và đặt hàng (OrderService) dùng chung hàm này.
public static class ShipmentFeeAllocation
{
    public static Dictionary<int, decimal> Allocate(
        FulfillmentParcel shipment,
        ShippingRateResultClassified rate)
    {
        var items = shipment.Parcels
            .SelectMany(x => x.Items)
            .Where(x => x.Quantity > 0)
            .GroupBy(x => x.ProductVariantId)
            .OrderBy(x => x.Key)
            .Select(x => (
                ProductVariantId: x.Key,
                Weight: x.Sum(i => i.UnitWeight * i.Quantity),
                Quantity: x.Sum(i => i.Quantity)))
            .ToList();

        return Allocate(rate.Rate, rate.Currency, items);
    }

    public static Dictionary<int, decimal> Allocate(
        decimal shipmentFee,
        string currency,
        IReadOnlyList<(int ProductVariantId, decimal Weight, int Quantity)> items)
    {
        // Thiếu cân nặng (spec = 0) ở mọi item -> chia theo số lượng
        var useWeight = items.Any(x => x.Weight > 0);

        var shares = items
            .Select(x => (x.ProductVariantId, useWeight ? x.Weight : (decimal)x.Quantity))
            .ToList();

        return MoneyAllocator.Allocate(shipmentFee, shares, currency);
    }
}
