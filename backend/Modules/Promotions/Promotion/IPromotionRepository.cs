using es;

public interface IPromotionRepository
    : IBaseRepository<Promotion>
{
    Task<List<Promotion>> GetCandidatePromotions(
    List<PromotionTargetItem> items);
    Task<List<Promotion>> GetByIdsAsync(List<int> promotionIds);
    Task<List<Promotion>> GetRelatedPromotionTags(List<PromotionTargetItem> ItemTags);
    Task<List<Promotion>>GetPromotionCategory(List<PromotionTargetItem> itemTags);
    Task<List<Promotion>>GetPromotionProductByProductVariantId(List<PromotionTargetItem>itemTags);
    Task<Promotion?> GetPromotionById(int id);

    Task<bool> PromotionNameExistsAsync(
        string name,
        int? excludePromotionId = null);

    Task<bool> PromotionCodeExistsAsync(
        string code,
        int? excludePromotionId = null);

    Task<PagedResult<PromotionResponseDto>>
        GetAllPromotions(QueryPromotionDto dto);
}