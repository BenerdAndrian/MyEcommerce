public class SplitShipmentDto
{
    public List<SplitShipmentParcelDto> Parcels { get; set; } = [];
}

public class SplitShipmentParcelDto
{
    public int ParcelId { get; set; }

    public List<SplitShipmentItemDto> Items { get; set; } = [];
}

public class SplitShipmentItemDto
{
    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }
}