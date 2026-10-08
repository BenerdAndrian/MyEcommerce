public class StockResponseDto
{
    public int StockID{set;get;}
    public int ProductVariantID{set;get;}
    public string ProductVariantName{set;get;} =null!;
    public int WarehouseID{set;get;}
    public string WarehouseName{set;get;} = null!;
    public int OnHand{set;get;}
    public int ReservedQuantity{set;get;}

    public int Available  => OnHand - ReservedQuantity;
}