public class AfterSalesDto
{
    // Id để mở chi tiết; trạng thái + ghi chú xử lý để danh sách hiện được kết quả (trước đây thiếu)
    public int AfterSaleId { get; set; }
    public AfterSaleRequestStatus AfterSaleRequestStatus { get; set; }
    public string? ResolutionNote { get; set; }

    public int OrderId { get; set; }

    public AfterSaleType AfterSaleType { get; set; }

    public ReturnReason? ReturnReason { get; set; }

    public ExchangeReason? ExchangeReason { get; set; }
    public DateTime RequestedAt{set;get;}
    // R3: cách gửi trả + cửa hàng dự kiến
    public ReturnMethod ReturnMethod { get; set; }
    public int? ReturnStoreId { get; set; }


}