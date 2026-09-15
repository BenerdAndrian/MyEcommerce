public class WarehouseResponseDto
{
    public int WarehouseID { get; set; }

    public string WarehouseName { get; set; } = null!;

    public int CountryId{set;get;}

    public string CountryName{set;get;} = null!;

    //tỉnh/thành
    public string? FirstUnitLocationName{set;get;}
    //phường
    public string? SecondUnitLocationName{set;get;}

    public string? PostalCode{set;get;}

    //địa chỉ + tên đường
    public string WarehouseAddress { get; set; } = null!;
}