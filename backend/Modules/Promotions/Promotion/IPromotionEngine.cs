public interface IPromotionEngine
{
    Task EvaluateAsync(int orderId,int promotionId,int userId);
}