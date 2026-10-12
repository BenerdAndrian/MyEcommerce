using es;

public interface IPromotionService
{
    Task<PagedResult<PromotionResponseDto>>
        GetAllPromotions(QueryPromotionDto dto);

    Task<PromotionDetailResponseDto>
        GetPromotionById(int id);

    Task<PromotionResponseDto>
        CreatePromotion(CreatePromotionDto dto);

    Task<PromotionResponseDto>
        UpdatePromotion(
            int id,
            UpdatePromotionDto dto);

    List<PromotionCandidate> GetUserAppliedPromotionCandidates(
    List<Promotion> userAppliedPromotions,
    List<PromotionTargetItem> items);

    Task DeletePromotion(int id);

    Task ActivatePromotion(int id);

    Task DeactivatePromotion(int id);

    Task<IEnumerable<OrderResponseDto>>
        GetPromotionOrders(int id);

    Task<IEnumerable<VoucherResponseDto>>
        GetPromotionVouchers(int id);

    Task<IEnumerable<CouponResponseDto>>
        GetPromotionCoupons(int id);
    Task<List<PromotionCandidate>> GetPromotionCandidates(
    List<PromotionTargetItem> items);
    Task<PromotionContext> PreparePromotionContext(
    List<PromotionEvaluateItem> items,
    int userId);
    Task<List<PromotionTargetItem>> PrepareTargetItems(
    List<PromotionEvaluateItem> items);

    Task<List<PromotionChange>> CheckoutReconcile(
    List<PromotionReconcileInput> inputs);

    Task<List<CheckoutPromotionCache>> CalculatePromotionsAsync(
    PromotionCalculationInput input);

    Task RecalculatePricingAsync(
        List<CheckoutItem> items,
        List<CheckoutPromotionCache> promotions,
        List<UserAppliedPromotionCache> userAppliedPromotions);

}