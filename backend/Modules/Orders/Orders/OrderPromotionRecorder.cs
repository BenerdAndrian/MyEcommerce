using es;

// Giữ chỗ lượt dùng mọi promotion đã áp dụng cho một đơn (tự động / voucher / coupon, decision 8: chỉ chốt khi item đã
// chốt) và ghi OrderPromotion. Một chỗ cho đặt hàng online và bán tại quầy (C4). Chạy trong transaction của caller.
public interface IOrderPromotionRecorder
{
    Task RecordAsync(Order order, IReadOnlyCollection<PromotionImplementation> implementations, PromotionEvaluationResultDto evaluation);
}

public class OrderPromotionRecorder(
    IPromotionVoucherRepository vouchers,
    IPromotionCouponRepository coupons,
    IPromotionUsageService usage,
    IOrderRepository orders) : IOrderPromotionRecorder
{
    public async Task RecordAsync(Order order, IReadOnlyCollection<PromotionImplementation> implementations, PromotionEvaluationResultDto evaluation)
    {
        var voucherIds = implementations.Where(x => x.VoucherId.HasValue).Select(x => x.VoucherId!.Value).Distinct().ToList();
        var couponIds = implementations.Where(x => x.CouponId.HasValue).Select(x => x.CouponId!.Value).Distinct().ToList();
        var voucherRows = voucherIds.Count == 0 ? [] : await vouchers.GetByVoucherIdsAsync(voucherIds);
        var couponRows = couponIds.Count == 0 ? [] : await coupons.GetByCouponIdsAsync(couponIds);

        var appliedPromotionIds = evaluation.Items
            .SelectMany(x => x.Promotions)
            .Concat(evaluation.Order?.Promotions ?? [])
            .Select(x => x.PromotionId)
            .Distinct()
            .ToList();

        // Chỉ giữ chỗ voucher/coupon mà promotion của nó thực sự được áp dụng
        var usedVouchers = voucherRows.Where(x => appliedPromotionIds.Contains(x.PromotionId)).ToList();
        var usedCoupons = couponRows.Where(x => appliedPromotionIds.Contains(x.PromotionId)).ToList();

        await usage.ReserveForOrderAsync(order, evaluation, usedVouchers, usedCoupons);

        foreach (var promotionId in appliedPromotionIds)
        {
            await orders.AddOrderPromotionAsync(new OrderPromotion
            {
                OrderId = order.Id,
                PromotionId = promotionId,
                PromotionVoucherId = usedVouchers.FirstOrDefault(x => x.PromotionId == promotionId)?.Id,
                PromotionCouponId = usedCoupons.FirstOrDefault(x => x.PromotionId == promotionId)?.Id,
                AppliedAt = DateTime.UtcNow
            });
        }
    }
}
