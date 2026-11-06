
using es;

public class OrderResponseDto
{
    public int OrderID { set; get; }
    public OrderFulfillmentStatus OrderFulfillmentStatus { set; get; }

    public PaymentStatus PaymentState { set; get; }
    // POS (business rule 39): kênh bán (0 Online, 1 Store) + cửa hàng bán (null với đơn online)
    public SalesChannel SalesChannel { set; get; }
    public int? StoreId { set; get; }
    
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
    // COD: phí thu hộ khách trả (đã cộng trong TotalAmount)
    public decimal CodFeeAmount { get; set; }
    // s15r: tổng add-on (đã cộng trong TotalAmount)
    public decimal AddOnAmount { get; set; }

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
    // s15r: add-on của dòng (bản chụp lúc đặt); dòng vật tư add-on (giấy gói…) có IsAddOnMaterial + dòng cha
    public List<OrderItemAddOnResponseDto> AddOns { get; set; } = new();
    // s15v 1d: tùy chọn chế biến của dòng ("Nhóm: Lựa chọn"); cùng món khác cách làm là dòng khác
    public List<string> Modifiers { get; set; } = new();
    public bool IsAddOnMaterial { get; set; }
    public int? AddOnParentOrderItemId { get; set; }
    // Vòng đời nhận hàng của item: FE dùng để hiện nút "xác nhận đã nhận" / "đổi trả" (còn hạn AfterSalesDeadline)
    public OrderItemReceiptStatus ReceiptStatus { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? AfterSalesDeadline { get; set; }
    public int ReturnedQuantity { get; set; }
}

public class OrderItemAddOnResponseDto
{
    public int AddOnId { get; set; }
    public string Name { get; set; } = "";
    public string? ChoiceLabel { get; set; }
    public string? Text { get; set; }
    public decimal UnitPrice { get; set; }
    public int ChargeQuantity { get; set; }
    public decimal Amount { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
}
