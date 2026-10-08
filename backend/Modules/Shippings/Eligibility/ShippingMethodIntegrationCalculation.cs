using es;

public class ShippingMethodIntegrateCalculation : IShippingMethodIntegrateCalculation
{
    public ShippingMethodIntegrateCalculation() { }

    public async Task<List<List<FullFillWarehouse>>> ShipmentClassified(List<List<FullFillWarehouse>> warehouseFulfillments, UserAddress userAddress)
    {
        foreach (var fullfillWarehouseGroup in warehouseFulfillments)
        {
            foreach (var warehouse in fullfillWarehouseGroup)
            {
                //calculate theo warehouse 
                var eligibleShippingMethods = await _warehouseShippingMethodRepository.GetEligibleMethodsByWarehouseId(warehouse.Warehouse.WarehouseID);
                if (eligibleShippingMethods == null || !eligibleShippingMethods.Any()) throw new BadRequestException("Warehouse này hiện không hỗ trợ shipping method nào cả.");
                //phân loại theo oversized
                var sysConfigs = await _shippingSystemConfigRepository.GetSystemConfigAsync();
                var orderItems = warehouse.OrderItemAvailables;

                warehouse.OrderItemAvailables = orderItems.Select(x =>
                {
                    //các sản phẩm có thể lưu spec ở cấp productId/productVariantId
                    var packagingSpecs = await _packagingSpecRepository.GetByProductVariantOrProductId(x.productVariantId, x.ProductId);
                    if (packagingSpecs == null) throw new BadRequestException("Sản phẩm này chưa được cấu hình thông số đóng gói.");
                    var IsOverSized = Compare(packagingSpecs, sysConfigs);
                   
                    if (IsOverSized)
                    {
                        return new OrderItemAvailable
                        {
                            productVariantId = x.productVariantId,
                            ProductId = x.ProductId,
                            Quantity = x.Quantity,
                            Classification = ParcelClassification.Oversized
                        };
                    }
               
                    return new OrderItemAvailable
                    {
                        productVariantId = x.productVariantId,
                        ProductId = x.ProductId,
                        Quantity = x.Quantity,
                        Classification = ParcelClassification.Normal
                    };
                });
            }

        }
        return warehouseFulfillments;
    }
     
     //phân loại giao hàng oversized
    private bool Compare(PackagingSpec packagingSpec, ShippingSystemConfig sysConfigs)
    {
        return
        packagingSpec.Weight >= sysConfigs.OversizedMaxWeight
        || packagingSpec.Height >= sysConfigs.OversizedMaxHeight
        || packagingSpec.Width >= sysConfigs.OversizedMaxWidth
        || packagingSpec.Length >= sysConfigs.OversizedMaxLength;
    }

    // phân loại giao hỏa tốc
    // private bool Compare(List<WarehouseShippingMethod> warehouseShippingMethod, Warehouse warehouse, UserAddress userAddress)
    // {
    //     var distance = GeoDistanceCalculator.HaversineDistanceKm(
    // userAddress.Latitude,
    // userAddress.Longitude,
    // warehouse.Latitude,
    // warehouse.Longitude);

    //     //hiện tại chỉ mới phân loại, chưa gọi rates nên chưa kiểm tra điều kiện MaxDeliveryDates đc.
    //     var superFastShippingMethod = warehouseShippingMethod.Any(x => x.ShippingMethod.ShipmentMethodType == ShippingMethodType.Fastest &&
    //     distance < x.ShippingMethod.MaxDistance);
    //     if (superFastShippingMethod) return true;
    //     return false;

    // }
}