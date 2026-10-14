using es;

public interface IPromotionRepository
    : IBaseRepository<Promotion>
{
    Task<List<Promotion>> GetCandidatePromotions(
    List<PromotionTargetItem> items);
    Task<List<Promotion>> GetByIdsAsync(List<int> promotionIds);
    Task<Promotion?> GetPromotionById(int id);

    Task<bool> PromotionNameExistsAsync(
        string name,
        int? excludePromotionId = null);

    Task<bool> PromotionCodeExistsAsync(
        string code,
        int? excludePromotionId = null);

    Task<PagedResult<PromotionResponseDto>>
        GetAllPromotions(QueryPromotionDto dto);

    // Promotion kèm Rules/Rewards/Targets để so sánh với snapshot trong checkout
    Task<List<Promotion>> GetForCheckoutReconcileAsync(List<int> promotionIds);
}
