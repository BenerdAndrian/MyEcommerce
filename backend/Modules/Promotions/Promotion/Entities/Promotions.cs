using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Promotions")]
    public class Promotion
    {
        [Key]
        public int PromotionId { get; set; }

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

        public RuleLogicalOperator? LogicalOperator { get; set; }

        public int Priority { get; set; }

        public bool IsStackable { get; set; }

        public bool IsActive { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? UpdatedAt { get; set; }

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