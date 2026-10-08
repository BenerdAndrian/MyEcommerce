
public class SuperFastItemShippingOptionDto
{
    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }

    public ItemShippingMethodDto? ShippingMethod { get; set; }

    public List<FulfillmentShipments>? Fulfillment { get; set; }
}