using es;

namespace backend.Tests.Orders;

public class GiftTests
{
    private static PromotionRewardResultDto GiftReward(int variantId, int quantity) => new()
    {
        RewardType = PromotionRewardTypes.Gifting,
        Gift = new RewardResultDto { ProductId = 99, ProductVariantId = variantId, Quantity = quantity }
    };

    private static OrderService.FulfillmentDraft Draft(params (int WarehouseId, int VariantId, int Quantity)[] lines)
    {
        var draft = new OrderService.FulfillmentDraft();

        foreach (var group in lines.GroupBy(x => x.WarehouseId))
        {
            var shipment = new OrderWarehouseShipment
            {
                ShipmentNumber = 1,
                ShippingType = ShippingType.DeliveryShipment,
                CheckoutShippingMethod = ShippingMethodType.Economy,
                Parcels = [new Parcel()]
            };

            draft.Warehouses[group.Key] = new OrderWarehouse
            {
                WarehouseId = group.Key,
                Items = group.Select(x => new OrderWarehouseItem { ProductVariantId = x.VariantId, Quantity = x.Quantity }).ToList(),
                Shipments = [shipment]
            };

            foreach (var line in group)
                draft.PrimaryWarehouseByVariant.TryAdd(line.VariantId, group.Key);
        }

        return draft;
    }

    private static Stock Stock(int warehouseId, int variantId, int onHand, int reserved = 0) => new()
    {
        WarehouseID = warehouseId,
        ProductVariantID = variantId,
        OnHand = onHand,
        ReservedQuantity = reserved
    };

    [Fact]
    public void Gift_requests_come_from_item_and_order_promotions_and_are_merged()
    {
        var evaluation = new PromotionEvaluationResultDto
        {
            Items =
            [
                new PromotionItemEvaluateResultDto
                {
                    ProductVariantId = 1,
                    Promotions = [new PromotionResultDto { PromotionId = 10, PromotionName = "a", Rewards = [GiftReward(50, 1), GiftReward(50, 1)] }]
                }
            ],
            Order = new OrderPromotionEvaluateResultDto
            {
                Promotions = [new PromotionResultDto { PromotionId = 20, PromotionName = "b", Rewards = [GiftReward(51, 2)] }]
            }
        };

        var requests = OrderService.CollectGiftRequests(evaluation);

        Assert.Equal(2, requests.Count);
        Assert.Contains(requests, x => x is { ProductVariantId: 50, Quantity: 2, PromotionId: 10, SourceVariantId: 1 });
        Assert.Contains(requests, x => x is { ProductVariantId: 51, Quantity: 2, PromotionId: 20, SourceVariantId: null });
    }

    [Fact]
    public void Gift_without_variant_is_not_requested()
    {
        var evaluation = new PromotionEvaluationResultDto
        {
            Order = new OrderPromotionEvaluateResultDto
            {
                Promotions = [new PromotionResultDto { PromotionId = 1, PromotionName = "x", Rewards = [GiftReward(0, 1)] }]
            }
        };

        Assert.Empty(OrderService.CollectGiftRequests(evaluation));
    }

    [Fact]
    public void Gift_prefers_the_warehouse_shipping_the_qualifying_item_and_respects_stock()
    {
        var draft = Draft((1, 7, 1), (2, 8, 1));
        var gift = new OrderService.GiftRequest(50, 2, 10, SourceVariantId: 8);

        var allocation = OrderService.AllocateGifts([gift], draft, [Stock(1, 50, 10), Stock(2, 50, 2)]);

        Assert.Equal(2, Assert.Single(allocation.Allocated).WarehouseId);

        // Warehouse 2 does not have enough (reserved by others) -> falls back to warehouse 1
        allocation = OrderService.AllocateGifts([gift], draft, [Stock(1, 50, 10), Stock(2, 50, 3, reserved: 2)]);
        Assert.Equal(1, Assert.Single(allocation.Allocated).WarehouseId);
    }

    [Fact]
    public void Gift_counts_the_orders_own_lines_of_the_same_variant()
    {
        // The order itself buys 3 of variant 50 from warehouse 1, which has 4 available
        var draft = Draft((1, 50, 3));

        var result = OrderService.AllocateGifts([new OrderService.GiftRequest(50, 2, 10, 50)], draft, [Stock(1, 50, 4)]);
        Assert.Empty(result.Allocated);
        Assert.Single(result.Dropped);
    }

    [Fact]
    // User s15: quà hết hàng bị bỏ (đơn vẫn đặt, có ghi chú), không bao giờ tạo quà "ảo"; quà khác còn hàng vẫn giữ
    public void Out_of_stock_gift_is_dropped_with_a_note_and_never_becomes_a_fake_item()
    {
        var draft = Draft((1, 7, 1));

        var result = OrderService.AllocateGifts(
            [new OrderService.GiftRequest(50, 1, 10, 7), new OrderService.GiftRequest(60, 1, 11, 7)], draft, [Stock(1, 60, 5)]);

        Assert.Equal(60, Assert.Single(result.Allocated).Request.ProductVariantId);
        Assert.Equal(50, Assert.Single(result.Dropped).ProductVariantId);
        Assert.Contains("#50", Assert.Single(OrderService.DroppedGiftNotes(result)));

        var order = new Order();
        order.OrderItems.Add(new OrderItem { ProductVariantID = 7, Quantity = 1 });
        order.OrderItems.Add(new OrderItem { ProductVariantID = 50, Quantity = 1, IsGift = true, GiftPromotionId = 10 });
        OrderService.RemoveDroppedGiftItems(order, result.Dropped);
        Assert.DoesNotContain(order.OrderItems, x => x.IsGift);
    }

    [Fact]
    public void Attached_gift_is_a_real_warehouse_and_parcel_line_and_flags_the_shipment_for_rerating()
    {
        var draft = Draft((1, 7, 1));
        var order = new Order { OrderWarehouses = draft.Warehouses.Values.ToList() };
        order.OrderItems.Add(new OrderItem { Id = 5, ProductVariantID = 7, Quantity = 1, UnitPrice = 100m });
        order.OrderItems.Add(new OrderItem { Id = 6, ProductVariantID = 50, Quantity = 2, UnitPrice = 0m, IsGift = true, GiftPromotionId = 10 });

        OrderService.AttachGifts(order, [new OrderService.GiftAllocation(new OrderService.GiftRequest(50, 2, 10, 7), 1)]);

        var warehouse = order.OrderWarehouses.Single();
        var giftLine = warehouse.Items.Single(x => x.Type == OrderWarehouseItemType.Gift);
        Assert.Equal(6, giftLine.OrderItemId);
        Assert.Equal(0m, giftLine.CheckoutShippingRatePerUnit);
        Assert.Equal(2, warehouse.TotalQuantity);

        var shipment = warehouse.Shipments.Single();
        Assert.True(shipment.IsManuallyAdjusted);
        Assert.Contains(shipment.Parcels.Single().ParcelItems, x => x.OrderItemId == 6 && x.Quantity == 2);
        Assert.Equal(1, order.OrderItems.Single(x => x.IsGift).WarehouseId);
    }
}
