namespace Application.Common.Geocoding;

public sealed class GeoCodingAddress
{
    public string CountryCode { get; set; } = null!;
    public string? AddressNumber { get; set; }
    public string? Street { get; set; }
    public string? Ward { get; set; }
    public string? District { get; set; }
    public string? City { get; set; }
    public string? Province { get; set; }
    public string? PostalCode { get; set; }
}
