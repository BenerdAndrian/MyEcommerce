using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("OrderPromotionRewards")]
    public class OrderPromotionReward
    {
        [Key]
        public int OrderPromotionRewardId { set; get; }
        public int OrderPromotionId { set; get; }
        public virtual OrderPromotion OrderPromotion { set; get; } = null!;
        public int PromotionRewardId { set; get; }
        public virtual PromotionReward PromotionReward { set; get; } = null!;
        public decimal DiscountValue { set; get; } = 0;
        public int? ProductVariantId { set; get; }
        public string? ProductName { get; set; }
        public string? ProductSKU { get; set; }
        public int? Quantity { set; get; }
    }
}