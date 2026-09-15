public interface IPromotionEngine
{
    Task<PromotionEvaluationResultDto> EvaluateAsync(
    List<OrderItemDto> items,
    int userId);
}