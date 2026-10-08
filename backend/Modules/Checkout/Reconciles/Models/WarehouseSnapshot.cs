public class WarehouseSnapshot
{
    public int WarehouseId { get; set; }

    public string WarehouseName { get; set; } = null!;

    public AddressSnapshot Address { get; set; } = null!;

    public bool IsActive { get; set; }
}

public class AddressSnapshot
{
    public string AddressDetail { get; set; } = null!;

    public string? StateProvince { get; set; }

    public string? City { get; set; }

    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }

    public int? WardId { get; set; }

    public int CountryId { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }
}