public class AfterSaleDetailDto
{
    public int AfterSaleId{set;get;}
    public int OrderId { get; set; }

    public AfterSaleType AfterSaleType { get; set; }

    public ReturnReason? ReturnReason { get; set; }

    public ExchangeReason? ExchangeReason { get; set; }
    public DateTime RequestedAt{set;get;}
    public DateTime? InspectedAt{set;get;}
    public string? Note{set;get;}
    // Ghi chú xử lý của shop (lý do từ chối, đóng yêu cầu...), khách xem được
    public string? ResolutionNote{set;get;}

    public AfterSaleItemDto AfterSaleItems{set;get;}
    public AfterSaleExchangeItemDto AfterSaleExchangeItems{set;get;}

    public InspectionStatus InspectionStatus{set;get;}
    public InspectionReason InspectionReason{set;get;}
    // Ghi chú kiểm định của kho (khách xem được lý do không đạt)
    public string? InspectionNote{set;get;}
    public AfterSaleRequestStatus AfterSaleRequestStatus{set;get;}
    public AfterSaleAddressSnapshotDto PickUpAddress{set;get;}
    public AfterSaleAddressSnapshotDto DeliveryAddress{set;get;}
    // R3: cách gửi trả + cửa hàng dự kiến (InStore: không có vận đơn trả, nhận tại quầy)
    public ReturnMethod ReturnMethod{set;get;}
    // Ảnh minh chứng khách gửi (hàng lỗi / sai) — Admin / kho xem khi duyệt và kiểm hàng, khách xem lại
    public List<string> ImageUrls { get; set; } = [];
    public int? ReturnStoreId{set;get;}
    
}

public class AfterSaleItemDto
{
    public int OrderItemId{set;get;}
    public int ProductVariantId{set;get;}
    public int ReturnQuantity{set;get;}
    // Hàng trả: tên sản phẩm + SKU (màn kho không đọc được đơn của Admin)
    public string? ProductName{set;get;}
    public string? Sku{set;get;}
}

public class AfterSaleExchangeItemDto
{
    public int ProductVariantId{set;get;}
    public int ExchangeQuantity{set;get;}
    // Hàng đổi sang: tên sản phẩm + SKU phiên bản (để màn chi tiết không chỉ hiện mã)
    public string? ProductName{set;get;}
    public string? Sku{set;get;}
    // s15t: add-on của món thay thế (tính vào chênh lệch giá)
    public List<OrderItemAddOnResponseDto> AddOns{set;get;} = [];
}