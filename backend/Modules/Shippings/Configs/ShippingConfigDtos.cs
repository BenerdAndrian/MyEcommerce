// Cấu hình vận chuyển do admin nhập (đơn vị như PackagingSpec/Parcel: gram, cm).
// Giới hạn parcel/oversized là append-only: dòng mới thay thế dòng cũ, lịch sử giữ cho audit.

public class ParcelLimitsDto
{
    public decimal MaxParcelWeight { get; set; }
    public decimal MaxParcelLength { get; set; }
    public decimal MaxParcelWidth { get; set; }
    public decimal MaxParcelHeight { get; set; }
    public decimal MaxParcelDimensionSum { get; set; }
}

public class OversizedLimitsDto
{
    public decimal OversizedMaxWeight { get; set; }
    public decimal OversizedMaxLength { get; set; }
    public decimal OversizedMaxWidth { get; set; }
    public decimal OversizedMaxHeight { get; set; }
    public decimal OversizedMaxDimensionSum { get; set; }
}

public class ShippingLimitsResponseDto
{
    public ParcelLimitsDto? ParcelLimits { get; set; }
    public DateTime? ParcelLimitsUpdatedAt { get; set; }
    public OversizedLimitsDto? OversizedLimits { get; set; }
    public DateTime? OversizedLimitsUpdatedAt { get; set; }
}

public class WarehouseShippingMethodDto
{
    public int WarehouseId { get; set; }
    public int ShippingMethodId { get; set; }
    public string ShippingMethodName { get; set; } = string.Empty;
    public ShippingMethodType ShipmentMethodType { get; set; }
    public bool IsActive { get; set; }
    // false = kho chưa có dòng cho phương thức này (liệt kê để Admin bật; IsActive luôn false)
    public bool HasWarehouseSetting { get; set; }
}

public class SetWarehouseShippingMethodDto
{
    public bool IsActive { get; set; }
}

public class WarehouseShippingProviderDto
{
    public int WarehouseId { get; set; }
    public string ProviderCode { get; set; } = string.Empty;
    public string ProviderName { get; set; } = string.Empty;
    // Danh mục bật provider; HasAdapter = đã tích hợp; IsConfigured = có credentials
    public bool IsProviderActive { get; set; }
    public bool HasAdapter { get; set; }
    public bool IsConfigured { get; set; }
    // Kho này có dùng provider không
    public bool IsEnabled { get; set; }
    public string? ExternalShopId { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class SetWarehouseShippingProviderDto
{
    public bool IsEnabled { get; set; }
    // Mã shop/điểm lấy hàng của kho ở provider (GHN ShopId). Không phải token. null = shop mặc định
    public string? ExternalShopId { get; set; }
}
