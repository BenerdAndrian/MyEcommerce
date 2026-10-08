using es;

public class AfterSaleAddressSnapshot
{
    public int AfterSaleId{set;get;}
    public LogisticAddressType LogisticAddressType{set;get;}
    public virtual AfterSales AfterSale{set;get;} = null!;
    public string ReceiverName{set;get;}
    public string PhoneNumber{set;get;}
    public string CountryName{set;get;}
    public string? StateProvince { get; set; }

    public string? City { get; set; }

    public string? PostalCode { get; set; }

    public string ProvinceName{set;get;}
    public string WardName{set;get;}
    public string AddressDetail { get; set; } = null!;

    // ============================
    // Geocoding
    // ============================

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }
 

}