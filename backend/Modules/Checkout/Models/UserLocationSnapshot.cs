public class UserLocationSnapshot
{
    public int CountryId { get; set; }
    // Dùng cho quốc tế
    public string? StateProvince { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }

    // Dùng riêng cho Việt Nam
    public int? ProvinceID { get; set; }

    public int? WardID { get; set; }

    public string AddressDetail { get; set; } = null!;
}