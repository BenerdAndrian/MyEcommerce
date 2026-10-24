public class UserAppliedPromotionEvaluationResult
{
    public PromotionEvaluationResultDto Evaluation { get; set; } = new();

    public List<AlignedPromotion> AutoPromotions { get; set; } = [];

    public List<PromotionConflictResult> RemovedPromotions { get; set; } = [];

    public List<AlignedPromotion> ActiveUserPromotions { get; set; } = [];

    // s15s: mã vừa áp không có hiệu lực → lý do (xung đột / chưa đủ điều kiện); null = đang áp hoặc không có mã mới
    public string? NewImplementationNotAppliedReason { get; set; }
}

// s15s: vì sao voucher / coupon vừa áp không có hiệu lực (thuần, test được)
public static class PromotionApplyRules
{
    public const string NotEligibleMessage =
        "Đơn hàng chưa đủ điều kiện áp dụng mã này (giá trị / số lượng / sản phẩm áp dụng).";

    public static string? NotAppliedReason(int? newPromotionId, IEnumerable<int> activePromotionIds, IEnumerable<PromotionConflictResult> removed)
    {
        if (newPromotionId == null || activePromotionIds.Contains(newPromotionId.Value))
            return null;

        var conflict = removed.FirstOrDefault(x => x.PromotionId == newPromotionId);
        return conflict != null && !string.IsNullOrWhiteSpace(conflict.Reason) ? conflict.Reason : NotEligibleMessage;
    }
}