using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Promotions")]
    public class Promotion : BaseEntity
    {
        [Required]
        [MaxLength(100)]
        public string PromotionCode { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string PromotionName { get; set; } = null!;

        [MaxLength(200)]
        public string? Description { get; set; }

        public int? UsageLimit { get; set; }

        public int UsedCount { get; set; }

        public int Reserve{set;get;}
        

        public RuleLogicalOperator? RuleLogicalOperator { get; set; }

        public int Priority { get; set; }

        public bool IsStackable { get; set; }

        // C2: kênh áp dụng (Online / Store / cả hai); PromotionChannelRules
        public PromotionChannels Channels { get; set; } = PromotionChannels.All;
        public bool IsActive { get; set; }

        public DateTime StartedAt { get; set; }

        public DateTime? EndedAt { get; set; }

        public bool IsUserAppliedPromotion { get; set; }

        public bool IsUnlimitedValidationTime { get; set; }

        public ICollection<PromotionRule> PromotionRules { get; set; }
            = new List<PromotionRule>();

        public ICollection<PromotionReward> PromotionRewards { get; set; }
            = new List<PromotionReward>();

        public ICollection<PromotionTarget> PromotionTargets { get; set; }
            = new List<PromotionTarget>();

        public ICollection<PromotionCoupon> PromotionCoupons { get; set; }
            = new List<PromotionCoupon>();

        public ICollection<PromotionVoucher> PromotionVouchers { get; set; }
            = new List<PromotionVoucher>();
    }
}