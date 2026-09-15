public class CreateOrderDto
{
    public int PaymentMethodId{set;get;}
    public int ShippingMethodId{set;get;}

    public List<OrderItemDto> Items { set; get; } = [];
}