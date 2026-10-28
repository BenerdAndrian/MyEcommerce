public class WarehouseResponseDto
{
    public int WarehouseID { get; set; }

    public string WarehouseName { get; set; } = null!;

    public string AddressDetail { get; set; } = null!;

    // SĐT liên hệ của kho (người nhận hàng trả; GHN bắt buộc)
    public string? ContactPhone { get; set; }

    public string? StateProvince { get; set; }

    public string? City { get; set; }

    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }

    public string? ProvinceName { get; set; }

    public int? WardId { get; set; }

    public string? WardName { get; set; }

    public int CountryId { get; set; }

    public string? CountryName { get; set; }

    // ISO-2 (gửi provider vận chuyển); null nếu Country chưa load: ShippingRateService tra theo CountryId
    public string? CountryCode { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    // s15g: thiếu thì client sửa kho (PUT cần IsActive) phải đoán trạng thái
    public bool IsActive { get; set; }

    // Nhận phân bổ đơn online (SF2)
    public bool AcceptsOnlineOrders { get; set; }
}