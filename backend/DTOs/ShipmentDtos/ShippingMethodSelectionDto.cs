public class ShippingMethodSelectionDto
{
    public int MethodId{set;get;}
    public List<OrderItemDto> Items{set;get;} = null!;
    public string ShippingAddress{set;get;} = null!;

}