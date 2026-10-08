public class ItemShippingOption
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }

    public bool IsSplit { get; set; }

    public List<ItemShippingMethodOption> ShippingMethods { get; set; } = [];
}