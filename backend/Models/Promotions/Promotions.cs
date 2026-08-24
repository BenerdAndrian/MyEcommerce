using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Promotions")]
    public class Promotion
    {
        [Key]
        public int PromotionId { set; get; }
        public string PromotionCode { set; get; } = null!;
        public string PromotionName { set; get; } = null!;
        public string? Description { set; get; } = null!;
        public int? UsageLimit { set; get; }
        public int UsedCount { set; get; }
        public int Priority { set; get; }
        public bool IsStackable { set; get; }
        public bool IsActivate{set;get;}
        public DateTime CreatedAt { set; get; }
        public DateTime UpdatedAt { set; get; }

        public ICollection<PromotionRule> PromotionRules = new List<PromotionRule>();
        public ICollection<PromotionReward> PromotionRewards = new List<PromotionReward>();
        public ICollection<PromotionCoupon> PromotionCoupons = new List<PromotionCoupon>();
        public ICollection<PromotionVoucher> PromotionVouchers = new List<PromotionVoucher>();
        public ICollection<ProgramPromotion> ProgramPromotions { get; set; }
    = new List<ProgramPromotion>();

    }
}