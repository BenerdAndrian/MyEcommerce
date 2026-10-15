
using es;

public class OrderResponseDto
{
    public int OrderID { set; get; }
    public OrderFulfillmentStatus OrderFulfillmentStatus { set; get; }

    public PaymentStatus PaymentState { set; get; }
    
    public string WarehouseName{set;get;} = null!;
    // Giá
    public decimal SubTotal { get; set; } //giá chưa có giá ship và áp khuyến mãi
    public decimal ShippingFee { get; set; }
    public bool ShippingInsuranceSelected { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; } //tổng giá sau khi áp khuyến mãi và giá ship

    // Snapshot thông tin giao hàng
    public string ReceiverName { get; set; } = null!;
    public string ReceiverPhone { get; set; } = null!;
    public string ShippingAddress { get; set; } = null!;

    public List<OrderItemResponseDto> OrderItems{set;get;} = new();

}

public class OrderItemResponseDto
{
    public int OrderItemID { get; set; }

    public int ProductVariantID { get; set; }

    public int ProductId{set;get;}

    public string ProductName { get; set; } = null!;


    public string SKU { get; set; } = null!;

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal TotalPrice { get; set; }
    public List<OptionValueResponseDto> OptionValues{set;get;} = null!;
}