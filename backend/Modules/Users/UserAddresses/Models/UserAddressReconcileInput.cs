public class UserAddressReconcileInput
{
    public int UserAddressId { get; set; }

    public string AddressDetail { get; set; } = null!;

    public string? StateProvince { get; set; }

    public string? City { get; set; }

    public string? PostalCode { get; set; }

    public string? ProvinceName { get; set; }

    public string? WardName { get; set; }

    public int CountryId { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }
}