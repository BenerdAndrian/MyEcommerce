public interface IPromotionEngine
{
    Task<PromotionEvaluationResultDto> EvaluateAsync(
    List<OrderItemDto> items,
    int userId);

    Task<UserAppliedPromotionEvaluationResult>
      EvaluateUserAppliedPromotionAsync(
          List<OrderItemDto> items,
          List<PromotionImplementation> existingImplementations,
          PromotionImplementation newImplementation,
          int userId);

    // Evaluate lại auto promotion + các voucher/coupon user đã áp dụng
    Task<UserAppliedPromotionEvaluationResult>
        RecalculatePromotionsAsync(
            List<OrderItemDto> items,
            List<PromotionImplementation> existingImplementations,
            int userId);

    // Áp dụng thêm voucher/coupon, giữ nguyên auto promotion đã evaluate.
    // newImplementation = null: không có voucher/coupon mới (vd. checkout giỏ không áp mã)
    Task<UserAppliedPromotionEvaluationResult>
        ApplyUserPromotionAsync(
            List<OrderItemDto> items,
            List<AlignedPromotion> autoPromotions,
            List<PromotionImplementation> existingImplementations,
            PromotionImplementation? newImplementation,
            int userId);
}