public class UpdateCampaignDto
{
    public int CampaignId { set; get; }
     public string Title { set; get; } = null!;
        //mô tả chiến dịch
        public string? Description { set; get; } = null!;
        //đoạn nội dung tóm tắt ngắn dùng để hiển thị cho user đọc
        public string SummaryContent{set;get;}=null!;
        public DateTime? StartedAt { set; get; }
        public DateTime? EndedAt { set; get; }

}
