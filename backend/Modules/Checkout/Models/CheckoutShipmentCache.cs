using es;

public class CheckoutShipmentCache
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = null!;
    public WarehouseLocationCache WarehouseLocations{set;get;} =null!;
    public decimal ShippingFee { get; set; }

    public DateTime EstimatedMinDays{set;get;}
    public DateTime EstimatedMaxDays{set;get;}

    public List<ParcelCache> Parcels { get; set; } = [];
}
