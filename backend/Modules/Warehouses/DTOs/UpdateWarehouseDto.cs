using System.ComponentModel.DataAnnotations;

public class UpdateWarehouseDto
{
    [Required]
    [StringLength(150)]
    public string WarehouseName { get; set; } = null!;

    [Required]
    [StringLength(255, MinimumLength = 5)]
    public string AddressDetail { get; set; } = null!;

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
}
