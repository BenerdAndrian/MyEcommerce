//api/coupon?Search=code&Descending=true&SortBy=UsageLimit&CurrentPage=2&PageSize=10
public class QueryCouponDto
{
    public bool? IsActive { get; set; }

    public bool Descending { get; set; }

    public DateTime? FromDate { get; set; }

    public DateTime? ToDate { get; set; }

    public string? SortBy { get; set; }

    public string? Search { get; set; }

    public int PageSize { get; set; } = 20;

    public int CurrentPage { get; set; } = 1;
}