using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("UserAddress")]
public class UserAddress : Entity
{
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

    public int? ProvinceId { get; set; }
    public virtual Province Province{set;get;} = null!:
    public int? WardId { get; set; }
    public Ward Ward{set;get;} =null!;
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