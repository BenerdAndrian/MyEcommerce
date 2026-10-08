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
}