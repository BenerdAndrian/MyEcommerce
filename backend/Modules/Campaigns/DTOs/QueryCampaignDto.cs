using System.Runtime.CompilerServices;

public class QueryCampaignDto : BaseQueryDto
{
    // null = không lọc (trước đây bool mặc định false: chỉ trả campaign đã tắt)
    public bool? IsActive{set;get;}
    
}