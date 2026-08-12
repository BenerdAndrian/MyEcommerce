using es;

public class UserAddress
{
    public int AddressID { get; set; }

    public int UserID { get; set; }
    public User User { get; set; } = null!;

    public string ReceiverName { get; set; } = null!;
    public string ReceiverPhone { get; set; } = null!;

    public string CountryName { get; set; } = null!;

    // Dùng cho quốc tế
    public string? StateProvince { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }

    // Dùng riêng cho Việt Nam
    public int? ProvinceID { get; set; }
    public Province? Province { get; set; }

    public int? WardID { get; set; }
    public Ward? Ward { get; set; }

    public string AddressDetail { get; set; } = null!;

    public bool IsDefault { get; set; }
}