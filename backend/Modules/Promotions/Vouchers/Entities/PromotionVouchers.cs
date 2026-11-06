using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionVouchers")]
    public class PromotionVoucher : BaseEntity
    {
       
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public string VoucherName{set;get;}=null!;
        public string VoucherCode{set;get;}=null!;
        public string Description{set;get;}=null!;
        public DateTime StartedAt{set;get;}
        public DateTime? EndedAt{set;get;}
        public TimeSpan? ValidTimeDays{set;get;}
        public bool IsActive{set;get;} = true;
        public int UsedCount{set;get;}
        public int ReserveQuantity{set;get;}
        public int UsageLimit{set;get;}
        // Khách tự lưu (VoucherClaims): bật = hiện ở trang ưu đãi cho khách bấm "Lưu"; ClaimLimit = số lượt lưu tối đa (0 = không giới hạn),
        // ClaimedCount = đã lưu (chỉ tăng bằng UPDATE có điều kiện)
        public bool IsClaimable{set;get;}
        public int ClaimLimit{set;get;}
        public int ClaimedCount{set;get;}
        public ICollection<UserVoucher> UserVouchers { get; set; } = new List<UserVoucher>();
    }
}