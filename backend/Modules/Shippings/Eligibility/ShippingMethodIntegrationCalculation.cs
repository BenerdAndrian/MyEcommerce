using es;

public class ShippingMethodIntegrateCalculation : IShippingMethodIntegrateCalculation
{
    private readonly IWarehouseShippingMethodRepository _warehouseShippingMethodRepository;
    private readonly IShippingSystemConfigRepository _shippingSystemConfigRepository;
    private readonly IPackagingSpecRepository _packagingSpecRepository;

    public ShippingMethodIntegrateCalculation(
        IWarehouseShippingMethodRepository warehouseShippingMethodRepository,
        IShippingSystemConfigRepository shippingSystemConfigRepository,
        IPackagingSpecRepository packagingSpecRepository)
    {
        _warehouseShippingMethodRepository = warehouseShippingMethodRepository;
        _shippingSystemConfigRepository = shippingSystemConfigRepository;
        _packagingSpecRepository = packagingSpecRepository;
    }

    // Phân loại từng item trong mỗi warehouse thành Normal/Oversized
    // theo spec đóng gói và ngưỡng oversized của hệ thống.
    public async Task<List<List<FullFillWarehouse>>> ShipmentClassified(List<List<FullFillWarehouse>> warehouseFulfillments, UserAddress userAddress)
    {
        var sysConfigs = await _shippingSystemConfigRepository.GetSystemConfigAsync();

        if (sysConfigs == null)
            throw new BadRequestException("Admin chưa cấu hình ngưỡng oversized cho vận chuyển.");

        foreach (var fullfillWarehouseGroup in warehouseFulfillments)
        {
            foreach (var warehouse in fullfillWarehouseGroup)
            {
                //calculate theo warehouse
                var eligibleShippingMethods = await _warehouseShippingMethodRepository.GetEligibleMethodsByWarehouseId(warehouse.Warehouse.WarehouseID);
                if (eligibleShippingMethods == null || !eligibleShippingMethods.Any()) throw new BadRequestException("Warehouse này hiện không hỗ trợ shipping method nào cả.");

                var classifiedItems = new List<OrderItemAvailable>();

                foreach (var item in warehouse.OrderItemAvailables)
                {
                    //các sản phẩm có thể lưu spec ở cấp productId/productVariantId
                    var packagingSpec = await _packagingSpecRepository.GetByProductVariantOrProductId(item.productVariantId, item.ProductId);
                    if (packagingSpec == null) throw new BadRequestException("Sản phẩm này chưa được cấu hình thông số đóng gói.");

                    classifiedItems.Add(new OrderItemAvailable
                    {
                        productVariantId = item.productVariantId,
                        ProductId = item.ProductId,
                        Quantity = item.Quantity,
                        AvailableQuantity = item.AvailableQuantity,
                        Classification = IsOversized(packagingSpec, sysConfigs)
                            ? ParcelClassification.Oversized
                            : ParcelClassification.Normal
                    });
                }

                warehouse.OrderItemAvailables = classifiedItems;
            }
        }

        return warehouseFulfillments;
    }

    // Phân loại hàng cồng kềnh NỘI BỘ (ngưỡng ShippingSystemConfig, không phải giới hạn carrier):
    // so 1 đơn vị đã đóng gói, cạnh đã chuẩn hóa L ≥ W ≥ H để không phụ thuộc thứ tự nhập.
    // Carrier vẫn có thể nhận/tính phụ phí/từ chối kiện cồng kềnh theo dịch vụ của họ.
    internal static bool IsOversized(PackagingSpec packagingSpec, ShippingSystemConfig sysConfigs)
    {
        var (length, width, height) = PackagingDimensions.Normalize(
            packagingSpec.Length, packagingSpec.Width, packagingSpec.Height);

        return
        packagingSpec.Weight >= sysConfigs.OversizedMaxWeight
        || height >= sysConfigs.OversizedMaxHeight
        || width >= sysConfigs.OversizedMaxWidth
        || length >= sysConfigs.OversizedMaxLength
        || (sysConfigs.OversizedMaxDimensionSum > 0 &&
            length + width + height >= sysConfigs.OversizedMaxDimensionSum);
    }
}
