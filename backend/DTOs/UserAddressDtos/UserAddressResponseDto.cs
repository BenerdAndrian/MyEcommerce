public class UserAddressResponseDto
{
    public string ReceiverName{set;get;} = null!;
    public string ReceiverPhone{set;get;} = null!;
    public int AddressID { get; set; }
    public string CountryName{set;get;} = null!;
    public string? FirstUnitName{set;get;}
    public string? SecondUnitName{set;get;}
    
    //số nhà + tên đường
    public string AddressDetail { get; set; } = null!;
    public string? PostalCode{set;get;}
    public bool IsDefault { get; set; }
}