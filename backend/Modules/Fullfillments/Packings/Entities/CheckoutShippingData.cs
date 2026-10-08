using System.ComponentModel.DataAnnotations.Schema;

[Table("CheckoutShippingData")]
public class CheckoutShippingData : Entity
{
    public string ShippingMethod{set;get;}
    public string ShippingCarrier{set;get;}
    public int DeliveryDays{set;get;}
}