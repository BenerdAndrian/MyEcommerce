using System.ComponentModel.DataAnnotations;
using es;

public class UserAddress : BaseEntity
{
    [Key]
    public int AddressID { get; set; }

    public int UserID { get; set; }
    public virtual User User { get; set; } = null!;

    public string ReceiverName { get; set; } = null!;
    public string ReceiverPhone { get; set; } = null!;

    public int CountryId { get; set; }

    // Dùng cho quốc tế
    public string? StateProvince { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }

    // Dùng riêng cho Việt Nam
    public int? ProvinceID { get; set; }
    public virtual Province? Province { get; set; }

    public int? WardID { get; set; }
    public virtual Ward? Ward { get; set; }

    public string AddressDetail { get; set; } = null!;

    public bool IsDefault { get; set; }
    
}