
public class UserOrderResponseDto
{
    public int OrderID { set; get; }
    public OrderFulfillmentStatus OrderFulfillmentStatus { set; get; }

    public PaymentStatus PaymentState { set; get; }

    // Giá
    public decimal SubTotal { get; set; } //giá chưa có giá ship và áp khuyến mãi
    public decimal ShippingFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; } //tổng giá sau khi áp khuyến mãi và giá ship

    // Snapshot thông tin giao hàng
    public string ReceiverName { get; set; } = null!;
    public string ReceiverPhone { get; set; } = null!;
    public string ShippingAddress { get; set; } = null!;


}
