public class CheckoutShipmentDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = null!;

    public decimal ShippingFee { get; set; }

    public DateTime EstimatedMinDays{set;get;}
    public DateTime EstimatedMaxDays{set;get;}

    public List<ParcelResponseDto> Parcels { get; set; } = [];
}
