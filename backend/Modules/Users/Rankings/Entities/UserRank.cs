using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("UserRanks")]
    public class UserRank : Entity
    {
      
        public int UserId{set;get;}
        public virtual User User{set;get;} = null!;
        public int RankId{set;get;}
        public virtual Rank Rank{set;get;} = null!;
        public int CurrentPoints{set;get;}
        
        public DateTime? RecentUpRankAt{set;get;}
        public DateTime? RecentDownRankAt{set;get;}
        //expiredAt = null sẽ là rank hiện tại của user
        public DateTime? ExpiredAt{set;get;}

        // Hết kỳ của hạng hiện tại (bắt đầu + Rank.ExpirationDays; null = không hết hạn). Tới hạn thì LoyaltyService
        // xét lại: đủ điểm → gia hạn, thiếu → xuống hạng (s15e tích điểm)
        public DateTime? ValidUntil{set;get;}

        // s15q: đã nhắc khách sắp hết kỳ hạng (1 lần mỗi kỳ; gia hạn → xóa để kỳ mới nhắc lại)
        public DateTime? ExpiryReminderSentAt{set;get;}


    }
}