using es;

public interface IPromotionRepository
    : IBaseRepository<Promotion>
{
    // C2: chỉ khuyến mại tự động áp được ở kênh bán này
    // ownPromotionIds: khuyến mại đơn đang tính lại đã dùng → không loại vì hết lượt (lượt của chính đơn đó)
    Task<List<Promotion>> GetCandidatePromotions(
    List<PromotionTargetItem> items, SalesChannel channel = SalesChannel.Online, IReadOnlyCollection<int>? ownPromotionIds = null);
    Task<List<Promotion>> GetByIdsAsync(List<int> promotionIds);
    Task<Promotion?> GetPromotionById(int id);
    Task<Promotion?> GetPromotionForUpdateAsync(int id);

    Task<bool> PromotionNameExistsAsync(
        string name,
        int? excludePromotionId = null);

    Task<bool> PromotionCodeExistsAsync(
        string code,
        int? excludePromotionId = null);

    Task<PagedResult<PromotionResponseDto>>
        GetAllPromotions(QueryPromotionDto dto);

}
