using es;

public class ShippingMethodIntegrateCalculation : IShippingMethodIntegrateCalculation
{
    public ShippingMethodIntegrateCalculation() { }

    public async Task<List<List<FullFillWarehouse>>> ShipmentClassified(List<List<FullFillWarehouse>> warehouseFulfillments,UserAddress userAddress)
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
                    var packagingSpecs = await _packagingSpecRepository.GetByProductVariantOrProductId(x.productVariantId,x.ProductId);
                    if(packagingSpecs == null) throw new BadRequestException("Sản phẩm này chưa được cấu hình thông số đóng gói.");
                    var IsOverSized = Compare(packagingSpecs, sysConfigs);
                    var IsNearDistanced = Compare(eligibleShippingMethods,warehouse.Warehouse, userAddress);
                    if (IsOverSized)
                    {
                        return new OrderItemAvailable
                        {
                            productVariantId = x.productVariantId,
                            ProductId = x.ProductId,
                            Quantity = x.Quantity,
                            ShipmentClassified = "Oversized"
                        };
                    }
                       return new OrderItemAvailable
                        {
                            productVariantId = x.productVariantId,
                            ProductId = x.ProductId,
                            Quantity = x.Quantity,
                            ShipmentClassified = "Normal"
                        };
                });
            }

        }
        return warehouseFulfillments;
    }

    private bool Compare(PackagingSpec packagingSpec, ShippingSystemConfig sysConfigs)
    {
        return 
        packagingSpec.Weight >= sysConfigs.OversizedMaxWeight
        ||packagingSpec.Height >= sysConfigs.OversizedMaxHeight
        ||packagingSpec.Width >= sysConfigs.OversizedMaxWidth
        ||packagingSpec.Length >= sysConfigs.OversizedMaxLength;
    }

    private bool Compare(WarehouseShippingMethod warehouseShippingMethod, Warehouse warehouse, UserAddress userAddress)
    {
        //các warehouseMethod phải đang đc activate(đã tính trước đó)
        //so sách MaxDistance
        
    }
}