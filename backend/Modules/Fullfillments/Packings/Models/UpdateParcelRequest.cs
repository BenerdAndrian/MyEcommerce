public class UpdateParcelRequest
{
    public int OrderWarehouseShipmentId{set;get;}
    public int ParcelId{set;get;}
    public List<UpdateParcelItem> UpdateParcelItem{set;get;}
}

public class UpdateParcelItem
{
    public int ProductVariantId{set;get;}
    public int Quantity{set;get;}
}