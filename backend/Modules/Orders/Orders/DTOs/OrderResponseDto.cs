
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
    // s15q: điểm thưởng đã dùng và số tiền được giảm (đã trừ trong TotalAmount)
    public int LoyaltyPointsUsed { get; set; }
    public decimal LoyaltyDiscountAmount { get; set; }

    // Snapshot thông tin giao hàng
    public string ReceiverName { get; set; } = null!;
    public string ReceiverPhone { get; set; } = null!;
    public string ShippingAddress { get; set; } = null!;

    // s15r: ghi chú của khách cho cả đơn (sửa được khi còn chờ xác nhận)
    public string? CustomerNote { get; set; }

    public List<OrderItemResponseDto> OrderItems{set;get;} = new();

    // Tiền tệ + mốc thời gian để hiển thị danh sách/chi tiết (s15)
    public string Currency { get; set; } = "VND";
    public DateTime CreatedAt { get; set; }
    // Hạn thanh toán online (null = COD/đơn cũ): FE hiện đếm ngược và nút "thanh toán lại"
    public DateTime? PaymentExpiresAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CustomerReceivedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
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

    // Ảnh của variant (ProductImageRules: ảnh riêng variant → ảnh chung sản phẩm)
    public string? ImageUrl { get; set; }
    public bool IsGift { get; set; }
    // s15r: ghi chú của khách cho dòng này
    public string? CustomerNote { get; set; }
    // Vòng đời nhận hàng của item: FE dùng để hiện nút "xác nhận đã nhận" / "đổi trả" (còn hạn AfterSalesDeadline)
    public OrderItemReceiptStatus ReceiptStatus { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? AfterSalesDeadline { get; set; }
    public int ReturnedQuantity { get; set; }
}