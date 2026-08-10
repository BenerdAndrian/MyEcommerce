public class StockResponseDto
{
    public int StockID{set;get;}
    public int ProductVariantID{set;get;}
    public int WarehouseID{set;get;}
     public int OnHand{set;get;}
    public int ReservedQuantity{set;get;}

    public int Available  => OnHand - ReservedQuantity;
}