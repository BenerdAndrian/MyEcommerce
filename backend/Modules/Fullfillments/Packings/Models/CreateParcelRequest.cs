
public class CreateParcelRequest
{
    public int OrderWarehouseShipmentId{set;get;}
    public List<CreateParcelItem> CreateParcelItems{set;get;}
}

public class CreateParcelItem
{
    public int OrderItemId{set;get;}
    public int ProductVariantId{set;get;}
    public int Quantity{set;get;}
}

