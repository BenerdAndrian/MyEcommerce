public class CampaignDetailResponseDto
{
     // s15s: thiếu id (FE không gọi tiếp ảnh / khuyến mãi được)
     public int CampaignId { set; get; }
     public string Title { set; get; } = null!;
        //mô tả chiến dịch
        public string? Description { set; get; } = null!;
        //đoạn nội dung tóm tắt ngắn dùng để hiển thị cho user đọc
        public string SummaryContent{set;get;}=null!;
        public bool IsActive { set; get; } = true;
        public DateTime? StartedAt { set; get; }
        public DateTime? EndedAt { set; get; }

        public List<PromotionResponseDto> Promotions{set;get;} = [];
        public List<string>? ImageUrls{set;get;}
        // s15s: ảnh của chiến dịch (id để Admin xóa: DELETE api/Campaigns/{id}/images/{imageId})
        public List<CampaignImageDto> Images{set;get;} = [];
}

public class CampaignImageDto
{
    public int ImageId { set; get; }
    public string ImageUrl { set; get; } = null!;
    public string Title { set; get; } = null!;
    public string? Description { set; get; }
    public DateTime UploadedAt { set; get; }
}