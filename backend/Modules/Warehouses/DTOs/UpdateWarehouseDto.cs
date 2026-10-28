using System.ComponentModel.DataAnnotations;

public class UpdateWarehouseDto
{
    [Required]
    [StringLength(150)]
    public string WarehouseName { get; set; } = null!;

    [Required]
    [StringLength(255, MinimumLength = 5)]
    public string AddressDetail { get; set; } = null!;

    // SĐT liên hệ của kho (người nhận hàng trả; GHN bắt buộc)
    [System.ComponentModel.DataAnnotations.StringLength(20)]
    [System.ComponentModel.DataAnnotations.RegularExpression(@"^\+?[0-9]{8,15}$", ErrorMessage = "Số điện thoại không hợp lệ.")]
    public string? ContactPhone { get; set; }

    // International
    [StringLength(100)]
    public string? StateProvince { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    // Vietnam
    public int? ProvinceId { get; set; }

    public int? WardId { get; set; }

    [Required]
    public int CountryId { get; set; }

    // Geocoding: bắt buộc khi địa chỉ thay đổi (token từ POST api/Warehouse/preview).
    // Lat/Lng chỉ dùng khi preview không đủ tin cậy (user chọn trên map).
    public Guid? PreviewToken { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public bool IsActive { get; set; }

    // Nhận phân bổ đơn online; null = giữ nguyên (sửa) / có (tạo)
    public bool? AcceptsOnlineOrders { get; set; }
}
