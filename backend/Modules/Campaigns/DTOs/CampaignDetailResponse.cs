public class CampaignDetailResponseDto
{
     public string Title { set; get; } = null!;
        //mô tả chiến dịch
        public string? Description { set; get; } = null!;
        //đoạn nội dung tóm tắt ngắn dùng để hiển thị cho user đọc
        public string SummaryContent{set;get;}=null!;
        public bool IsActive { set; get; } = true;
        public DateTime? StartedAt { set; get; }
        public DateTime? EndedAt { set; get; }

        public List<PromotionResponseDto>? Promotions{set;get;}
        public List<string>? ImageUrls{set;get;}
        
}