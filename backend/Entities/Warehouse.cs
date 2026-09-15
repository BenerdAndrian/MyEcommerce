using System.ComponentModel.DataAnnotations;

public class Warehouse : Entity
{
    [Required]
    [StringLength(150)]
    public string WarehouseName { get; set; } = null!;

    [Required]
    [StringLength(255)]
    public string AddressDetail { get; set; } = null!;

    [StringLength(100)]
    public string? StateProvince { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }

    public int? WardId { get; set; }

    public int CountryId { get; set; }

    public bool IsActive { get; set; }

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