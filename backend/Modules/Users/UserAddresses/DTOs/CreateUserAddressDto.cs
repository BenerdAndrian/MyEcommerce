using System.ComponentModel.DataAnnotations;

namespace Application.Addresses.DTOs;

public class CreateUserAddressDto
{
    [Required]
    public string ReceiverName { get; set; } = null!;

    [Required]
    [Phone]
    [StringLength(20)]
    public string ReceiverPhone { get; set; } = null!;

    [Required]
    public int CountryId { get; set; }

    [StringLength(100)]
    public string? StateProvince { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(20)]
    public string? PostalCode { get; set; }

    public int? ProvinceId { get; set; }
    public int? WardId { get; set; }

    [Required]
    [StringLength(255, MinimumLength = 5)]
    public string AddressDetail { get; set; } = null!;

    public bool IsDefault { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    // Token từ POST api/UserAddress/preview (bắt buộc khi tạo / đổi địa chỉ)
    public Guid? PreviewToken { get; set; }
}
