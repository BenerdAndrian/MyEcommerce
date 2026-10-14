namespace backend.Tests.Pricing;

public class OrderShippingSnapshotTests
{
    [Fact]
    public void Net_fee_is_split_over_the_item_shipments_and_reconciles()
    {
        var shipmentA = new OrderWarehouseShipment();
        var shipmentB = new OrderWarehouseShipment();
        var itemW1 = new OrderWarehouseItem { ProductVariantId = 20, Quantity = 1 };
        var itemW2 = new OrderWarehouseItem { ProductVariantId = 20, Quantity = 2 };
        var item10 = new OrderWarehouseItem { ProductVariantId = 10, Quantity = 1 };

        var pieces = new List<OrderService.ShippingFeePiece>
        {
            new(10, shipmentA, item10, 15_000m),
            new(20, shipmentA, itemW1, 15_000m),
            new(20, shipmentB, itemW2, 20_000m)
        };

        var selected = new Dictionary<int, ItemShippingMethodDto>
        {
            [10] = new() { TotalShippingFee = 15_000m, TotalPromotionAppliedShippingFee = 15_000m },
            // variant 20 has a 10 000 shipping reward on its 35 000
            [20] = new() { TotalShippingFee = 35_000m, TotalPromotionAppliedShippingFee = 25_000m }
        };

        OrderService.ApplyShippingFeePieces(pieces, selected, "VND");

        // 25 000 split 15:20 -> 10 714 / 14 286 (largest remainder)
        Assert.Equal(15_000m + 10_714m, shipmentA.CheckoutShippingCost);
        Assert.Equal(14_286m, shipmentB.CheckoutShippingCost);
        Assert.Equal(40_000m, shipmentA.CheckoutShippingCost + shipmentB.CheckoutShippingCost);

        Assert.Equal(15_000m, itemW1.CheckoutShippingFee);
        Assert.Equal(15_000m - 10_714m, itemW1.CheckoutShippingDiscount);
        Assert.Equal(7_143m, itemW2.CheckoutShippingRatePerUnit);
        Assert.Equal(0m, item10.CheckoutShippingDiscount);
    }

    [Fact]
    public void Gross_share_mismatch_rejects_the_order()
    {
        var pieces = new List<OrderService.ShippingFeePiece>
        {
            new(10, new OrderWarehouseShipment(), new OrderWarehouseItem { Quantity = 1 }, 10_000m)
        };

        var selected = new Dictionary<int, ItemShippingMethodDto>
        {
            [10] = new() { TotalShippingFee = 12_000m, TotalPromotionAppliedShippingFee = 12_000m }
        };

        Assert.Throws<BadRequestException>(() =>
            OrderService.ApplyShippingFeePieces(pieces, selected, "VND"));
    }
}
