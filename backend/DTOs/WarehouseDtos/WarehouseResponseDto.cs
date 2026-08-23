public class WarehouseResponseDto
{
    public int WarehouseID { get; set; }

    public string WarehouseName { get; set; } = null!;

    public int CountryId{set;get;}

    public string CountryName{set;get;} = null!;

    public string? FirstUnitLocationName{set;get;}
    public string? SecondUnitLocationName{set;get;}

    public string WarehouseAddress { get; set; } = null!;
}