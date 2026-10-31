public class ReturnRequestModel
{
    public int OrderId{set;get;}
    public int OrderItemId{set;get;}
    public int ProductVariantId{set;get;}
    public int Quantity{set;get;}
    public ReturnReason Reason{set;get;}
    public string? Note{set;get;}
    // Ảnh minh chứng tùy chọn (service bỏ qua khi rỗng); không-null làm model binding bắt buộc gửi ảnh (live check s15v R3)
    public List<IFormFile>? ImageFiles{set;get;}
     // R3: bỏ trống khi mang tới cửa hàng (nơi bàn giao = cửa hàng)
     public int? PickUpAddressId{set;get;}
    // R3: 0 Carrier (vận đơn trả hàng) | 1 InStore (mang tới cửa hàng, ReturnStoreId = cửa hàng dự kiến) | 2 SelfShip (khách tự gửi)
    public ReturnMethod ReturnMethod{set;get;}
    public int? ReturnStoreId{set;get;}
    // 2026-11-01 (CM7): lý do phía khách, phí gửi trả ≥ tiền hoàn → khách đồng ý trả trước phần chênh để hãng tới lấy
    public bool PayShippingDifference{set;get;}

}