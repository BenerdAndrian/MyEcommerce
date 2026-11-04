public class AfterSalesQueryDto :BaseQueryDto
{
    public AfterSaleType? AfterSaleType{set;get;}

    // Lọc theo trạng thái yêu cầu (nhiều giá trị: ?Statuses=2&Statuses=0); rỗng = mọi trạng thái
    public List<AfterSaleRequestStatus>? Statuses { get; set; }
}
