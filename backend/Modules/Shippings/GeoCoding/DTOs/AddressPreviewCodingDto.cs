
public class PreviewAddressDto
{
    public int CountryId { get; set; }

    public string? StateProvince { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }
    public int? WardId { get; set; }

    public string? AddressNumber { get; set; }
    public string? Street { get; set; }

    public string? AddressDetail { get; set; }
}

public class AddressGeocodingPreviewDto
{
    public Guid PreviewToken { get; set; }
    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public GeoCodingProvider? Provider { get; set; }

    public GeocodingConfidence? Confidence { get; set; }

    public GeocodingAccuracy? Accuracy { get; set; }

    public bool IsReliable { get; set; }

    public bool NeedsConfirmation { get; set; }
}