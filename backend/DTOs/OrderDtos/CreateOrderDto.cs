
using System.ComponentModel.DataAnnotations;
using es;

public class CreateOrderDto
{
    // Snapshot thông tin giao hàng

    public int PaymentMethodId{set;get;}
    public int ShippingMethodId{set;get;}

    public List<OrderItemDto> Items { set; get; } = [];
}