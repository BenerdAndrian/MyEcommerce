public class UserAddressResponseDto
{
    public string ReceiverName{set;get;} = null!;
    public string ReceiverPhone{set;get;} = null!;
    public int AddressID { get; set; }
    public string CountryName{set;get;} = null!;
    // s15t: id để form sửa chọn sẵn (null = quốc tế / địa chỉ cũ chưa khớp)
    public int CountryId{set;get;}
    public int? ProvinceId{set;get;}
    public int? WardId{set;get;}
    public string? StateProvince{set;get;}
    public string? City{set;get;}
    public string? FirstUnitName{set;get;}
    public string? SecondUnitName{set;get;}
    
    //số nhà + tên đường
    public string AddressDetail { get; set; } = null!;
    public string? PostalCode{set;get;}
    public bool IsDefault { get; set; }
}