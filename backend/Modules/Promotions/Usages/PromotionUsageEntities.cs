using System.ComponentModel.DataAnnotations.Schema;
using es;

public enum PromotionUsageStatus
{
    Reserved = 1,
    Consumed = 2,
    Released = 3
}

// Promotion được áp dụng bằng cách nào (promotion tự động, voucher hay coupon)
public enum PromotionUsageKind
{
    Automatic = 1,
    Voucher = 2,
    Coupon = 3
}

// Lượt dùng promotion của 1 order (decision 8): giữ chỗ lúc đặt hàng, chỉ Consumed khi mọi
// item nó áp lên đã chốt (khách xác nhận / hết 5 ngày / after-sale đã xử lý), Released khi
// order bị hủy hoặc mọi item nó áp lên đã bị trả hết. Mỗi lần đổi trạng thái có 1 event (audit).
[Table("PromotionUsageReservations")]
public class PromotionUsageReservation : Entity
{
    public int OrderId { get; set; }
    public virtual Order Order { get; set; } = null!;

    // null = khách vãng lai tại quầy (chỉ khuyến mại tự động; voucher / coupon luôn cần tài khoản)
    public int? UserId { get; set; }

    public int PromotionId { get; set; }

    public PromotionUsageKind Kind { get; set; }

    public int? PromotionVoucherId { get; set; }
    public int? UserVoucherId { get; set; }
    public int? PromotionCouponId { get; set; }

    public PromotionUsageStatus Status { get; set; } = PromotionUsageStatus.Reserved;

    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? LastReason { get; set; }

    // Các order item promotion áp lên (item-level: item được giảm; order-level: mọi item trả tiền)
    public virtual ICollection<PromotionUsageReservationItem> Items { get; set; }
        = new List<PromotionUsageReservationItem>();

    public virtual ICollection<PromotionUsageEvent> Events { get; set; }
        = new List<PromotionUsageEvent>();
}

[Table("PromotionUsageReservationItems")]
public class PromotionUsageReservationItem : Entity
{
    public int PromotionUsageReservationId { get; set; }
    public virtual PromotionUsageReservation Reservation { get; set; } = null!;

    public int OrderItemId { get; set; }
}

[Table("PromotionUsageEvents")]
public class PromotionUsageEvent : Entity
{
    public int PromotionUsageReservationId { get; set; }

    public PromotionUsageStatus? FromStatus { get; set; }
    public PromotionUsageStatus ToStatus { get; set; }

    public string Reason { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}
