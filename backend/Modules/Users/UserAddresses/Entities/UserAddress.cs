using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("UserAddress")]
public class UserAddress : Entity
{
    public int UserId{set;get;}
    public virtual User User{set;get;}
    [Required]
    [StringLength(150)]
    public string ReceiverName { get; set; } = null!;

    [Required]
    [StringLength(20)]
    public string ReceiverPhone { get; set; } = null!;

    public int CountryId { get; set; }
    public virtual Countries Country {set;get;} = null!;
    [StringLength(100)]
    public string? StateProvince { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }
    public string ProvinceName{set;get;}
    public string WardName{set;get;}
    // s15t (user duyệt 2026-10-23): id tỉnh/phường đã chọn (VN) để form sửa không phải tra theo tên; tên vẫn là snapshot.
    // Không FK: danh mục địa giới do seeder quản lý. null = địa chỉ quốc tế hoặc địa chỉ cũ không khớp được tên.
    public int? ProvinceId{set;get;}
    public int? WardId{set;get;}
    [Required]
    [StringLength(255)]
    public string AddressDetail { get; set; } = null!;

    public bool IsDefault { get; set; }

    // ============================
    // Geocoding
    // ============================

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public DateTime? GeocodedAt { get; set; }

    public GeoCodingProvider? GeocodingProvider { get; set; }

    public GeocodingConfidence? GeocodingConfidence { get; set; }

    public GeocodingAccuracy? GeocodingAccuracy { get; set; }

    public GeocodingSource? GeocodingSource { get; set; }
}