public class FulfillmentShipments
{
    public List<FulfillmentParcel> FulfillmentParcels{set;get;} = [];
    public decimal TotalShippingFee{set;get;}
    public DateTime MaxDeliveryDate{set;get;}
}