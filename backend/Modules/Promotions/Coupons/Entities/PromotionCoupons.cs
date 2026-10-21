using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionCoupons")]
    // Mã duy nhất (s15c): khách áp coupon bằng mã
    [Microsoft.EntityFrameworkCore.Index(nameof(Code), IsUnique = true)]
    public class PromotionCoupon : BaseEntity
    {
       
        public int PromotionId { set; get; }
        public virtual Promotion Promotion { set; get; } = null!;
        [System.ComponentModel.DataAnnotations.StringLength(CouponCodes.MaxLength)]
        public string Code { set; get; } = null!;
        public int? UsageLimit { set; get; }
        public int UsedCount { set; get; } = 0;
        // Lượt đang giữ chỗ cho order chưa chốt (PromotionUsageReservation)
        public int ReservedCount { set; get; } = 0;
        public string Description { set; get; } = null!;
        public DateTime StartedAt { set; get; }
        public DateTime? EndedAt { set; get; }

        public bool IsActive { set; get; } = true;


    }
}