using es;

// s15v O3-1 (design/store-fulfilment.md §10): đơn tạo sẵn tại quầy để khách nhận sau tại cửa hàng không đi qua checkout, nhưng phải có
// đúng cấu trúc của đơn nhận tại cửa hàng online (CC1a): một shipment StorePickup (phí 0, không carrier) + một kiện chứa MỌI dòng
// (hàng, quà, vật tư add-on) ở kho cửa hàng, trạng thái Packing → kho cửa hàng đóng gói / xác nhận (= "đã làm xong", O3f) → phiếu
// nhận hàng, giao tại quầy, hết hạn / hủy dùng lại nguyên code CC1b–CC1d. Gọi sau khi dòng hàng đã có Id (caller lưu).
public static class StorePickupShipmentBuilder
{
    public static OrderWarehouseShipment Attach(Order order, int warehouseId, DateTime now)
    {
        var orderWarehouse = order.OrderWarehouses.Single(x => x.WarehouseId == warehouseId);
        var shipment = new OrderWarehouseShipment
        {
            ShipmentNumber = orderWarehouse.Shipments.Count + 1,
            ShippingType = ShippingType.DeliveryShipment,
            Status = OrderWarehouseShipmentStatus.Packing,
            ShipmentPackingStatus = ShipmentPackingStatus.Packing,
            LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
            CheckoutShippingMethod = ShippingMethodType.StorePickup,
            CheckoutShippingMethodName = ShippingMethodType.StorePickup.ToString(),
            CheckoutCarrier = StorePickupPlanRules.Carrier,
            CheckoutService = StorePickupPlanRules.Service,
            CheckoutDeliveryDays = 0,
            CheckoutShippingCurrency = order.Currency,
            CheckoutShippingRate = 0m,
            SelectedShippingMethod = ShippingMethodType.StorePickup,
            SelectedCarrier = StorePickupPlanRules.Carrier,
            CreatedAt = now
        };
        var parcel = new Parcel { Status = ParcelStatus.Packing, ParcelEstimationStatus = ParcelEstimateStatus.Normal };
        foreach (var item in order.OrderItems.Where(x => x.WarehouseId == warehouseId))
        {
            var warehouseItem = new OrderWarehouseItem
            {
                ProductVariantId = item.ProductVariantID,
                OrderItemId = item.Id,
                Quantity = item.Quantity,
                Type = item.IsGift ? OrderWarehouseItemType.Gift : item.IsAddOnMaterial ? OrderWarehouseItemType.AddOnMaterial : OrderWarehouseItemType.Product,
                CheckoutShippingType = ShippingMethodType.StorePickup,
                CheckoutShippingRatePerUnit = 0m,
                CheckoutShippingData = new CheckoutShippingData
                {
                    ShippingMethod = ShippingMethodType.StorePickup.ToString(),
                    ShippingCarrier = StorePickupPlanRules.Carrier,
                    DeliveryDays = 0
                }
            };
            orderWarehouse.Items.Add(warehouseItem);
            parcel.ParcelItems.Add(new ParcelItem
            {
                ProductVariantId = item.ProductVariantID,
                OrderItemId = item.Id,
                OrderWarehouseItem = warehouseItem,
                Quantity = item.Quantity
            });
        }
        if (parcel.ParcelItems.Count == 0)
            throw new BadRequestException("Đơn không có hàng ở kho cửa hàng.");
        shipment.Parcels.Add(parcel);
        orderWarehouse.Shipments.Add(shipment);
        return shipment;
    }
}
