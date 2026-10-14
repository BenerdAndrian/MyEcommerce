//api/promotions?Search=X&IsActive=true&IsStackable=true&Descending=true&SortBy=CreatedAt&Page=2&PageSize=5
public class QueryPromotionDto : BaseQueryDto
{
    // null = không lọc (trước đây bool mặc định false: chỉ trả promotion đã tắt)
    public bool? IsActive{set;get;}
    public bool? IsStackable{set;get;}
    public bool? IsUserAppliedPromotion{set;get;}

}