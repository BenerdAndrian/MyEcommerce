public sealed class CheckoutCalculationState
{
    public List<OrderItemDto> OrderItems { get; set; } = [];

    public List<AlignedPromotion> AutoPromotions { get; set; } = [];

    public List<PromotionImplementation> UserAppliedImplementations { get; set; } = [];

    public CheckoutSession? ExistingSession { get; set; }
}