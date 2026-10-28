using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("Warehouse")]
public class Warehouse : Entity
{
    [Required]
    [StringLength(150)]
    public string WarehouseName { get; set; } = null!;

    [Required]
    [StringLength(255)]
    public string AddressDetail { get; set; } = null!;

    // SĐT liên hệ của kho: người nhận hàng trả (carrier như GHN bắt buộc SĐT người nhận)
    [System.ComponentModel.DataAnnotations.MaxLength(20)]
    public string? ContactPhone { get; set; }

    [StringLength(100)]
    public string? StateProvince { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }
    public virtual Province Province{set;get;} =null!;
    public int? WardId { get; set; }
    public virtual Ward Ward{set;get;} =null!;
    public int CountryId { get; set; }
    public virtual Countries Country{set;get;}
    public bool IsActive { get; set; }

    // s15v SF2 (design/store-fulfilment.md): kho có nhận phân bổ đơn online không (mặc định có). Tắt = kho vẫn hoạt động
    // (bán tại quầy, điều chuyển, đóng gói đơn đã phân bổ) nhưng không nhận đơn online mới. Luật: WarehouseFulfilmentRules.
    public bool AcceptsOnlineOrders { get; set; } = true;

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