
using System.ComponentModel.DataAnnotations;
using es;

public class BuyNowDto
{
    public int PaymentMethodId{set;get;}
    public int ShippingMethodId{set;get;}

    public OrderItemDto Item { set; get; } = null!;
}