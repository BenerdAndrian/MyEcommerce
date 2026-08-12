using System.ComponentModel.DataAnnotations;

public class CreateUserAddressDto
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string ReceiverName { get; set; } = null!;

    [Required]
    [Phone]
    [StringLength(20)]
    public string ReceiverPhone { get; set; } = null!;

    [Required]
    [StringLength(2, MinimumLength = 2)]
    public int CountryId { get; set; }

    // Dùng cho quốc tế
    [StringLength(100)]
    public string? StateProvince { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    // Dùng riêng cho Việt Nam
    public int? ProvinceID { get; set; }

    public int? WardID { get; set; }

    [Required]
    [StringLength(255, MinimumLength = 5)]
    public string AddressDetail { get; set; } = null!;

    public bool IsDefault { get; set; }
}

