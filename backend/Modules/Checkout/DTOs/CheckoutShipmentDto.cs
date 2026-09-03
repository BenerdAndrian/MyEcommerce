public class CheckoutShipmentDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = null!;

    public decimal ShippingFee { get; set; }

    public DateTime EstimatedMinDays{set;get;}
    public DateTime EstimatedMaxDays{set;get;}

    public List<CheckoutShipmentItemDto> Items { get; set; } = [];
}
public class CheckoutShipmentItemDto
{
    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }
}
