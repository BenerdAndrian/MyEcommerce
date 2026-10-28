using es;

// Tính lại checkout session (Redis) khi có thay đổi: reconcile phát hiện dữ liệu
// lệch DB, user áp/bỏ voucher-coupon, đổi địa chỉ, đổi phương thức vận chuyển.
// Promotion luôn đi qua PromotionEngine (quyết định 1); shipping đi qua
// ICheckoutShippingPlanner (giao: allocation -> parcel -> shipment -> rate -> tối ưu; nhận tại cửa hàng: phương án cố định).
public class CheckoutCalculationService : ICheckoutCalculationService
{
    private readonly IProductVariantService _productVariantService;
    private readonly IPromotionEngine _promotionEngine;
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly ICodAvailabilityPolicy _codAvailabilityPolicy;
    private readonly ICheckoutShippingPlanner _planner;

    public CheckoutCalculationService(
        IProductVariantService productVariantService,
        IPromotionEngine promotionEngine,
        IShipmentMethodRepository shipmentMethodRepository,
        IPaymentMethodRepository paymentMethodRepository,
        ICodAvailabilityPolicy codAvailabilityPolicy,
        ICheckoutShippingPlanner planner)
    {
        _planner = planner;
        _productVariantService = productVariantService;
        _promotionEngine = promotionEngine;
        _shipmentMethodRepository = shipmentMethodRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _codAvailabilityPolicy = codAvailabilityPolicy;
    }

    // =========================================================
    // MAIN REBUILD PIPELINE
    // =========================================================

    // =========================================================
    // USER ACTIONS
    // =========================================================

    public async Task<CheckoutSession> ApplyVoucherCalculationAsync(
        CheckoutSession session)
    {
        SyncUserAppliedImplementations(session);

        return await RecalculatePromotionAndTotalAsync(session);
    }

    public async Task<CheckoutSession> RemoveVoucherCalculationAsync(
        int voucherId,
        CheckoutSession session)
    {
        session.UserAppliedPromotions?.RemoveAll(x => x.VoucherId == voucherId);
        session.UserAppliedImplementations.RemoveAll(x => x.VoucherId == voucherId);

        return await RecalculatePromotionAndTotalAsync(session);
    }

    public async Task<CheckoutSession> ApplyCouponCalculationAsync(
        CheckoutSession session)
    {
        SyncUserAppliedImplementations(session);

        return await RecalculatePromotionAndTotalAsync(session);
    }

    public async Task<CheckoutSession> RemoveCouponCalculationAsync(
        int couponId,
        CheckoutSession session)
    {
        session.UserAppliedPromotions?.RemoveAll(x => x.CouponId == couponId);
        session.UserAppliedImplementations.RemoveAll(x => x.CouponId == couponId);

        return await RecalculatePromotionAndTotalAsync(session);
    }

    // Địa chỉ đổi -> warehouse/parcel/rate đổi theo; giữ method user đã chọn nếu còn
    public async Task<CheckoutSession> ChangingUserAddressCalculationAsync(
        CheckoutSession session)
    {
        await RebuildShippingOptionsAsync(session);
        await RecalculateShippingFeesAsync(session);

        RecalculateTotal(session);

        return session;
    }

    // Bật/tắt bảo hiểm -> giá trị khai báo của kiện đổi -> báo giá lại như đổi địa chỉ (giữ method đã chọn)
    public Task<CheckoutSession> ChangingShippingInsuranceCalculationAsync(
        CheckoutSession session) =>
        ChangingUserAddressCalculationAsync(session);

    // User đổi method (IsSelected trong session.Shipments) -> chỉ tính lại phí + tổng
    public async Task<CheckoutSession> ChangingShipmentMethodCalculationAsync(
        CheckoutSession session)
    {
        await RecalculateShippingFeesAsync(session);

        RecalculateTotal(session);

        return session;
    }

    // =========================================================
    // RESOLVE IMPACT
    // =========================================================

    // =========================================================
    // PRODUCT
    // =========================================================

    // =========================================================
    // PROMOTION (auto + voucher/coupon) qua PromotionEngine
    // =========================================================

    private async Task<CheckoutSession> RecalculatePromotionAndTotalAsync(
        CheckoutSession session)
    {
        await RecalculatePromotionsAsync(session);
        await RecalculateShippingFeesAsync(session);

        RecalculateTotal(session);

        return session;
    }

    private async Task RecalculatePromotionsAsync(
        CheckoutSession session)
    {
        var result =
            await _promotionEngine.RecalculatePromotionsAsync(
                ToOrderItems(session),
                session.UserAppliedImplementations,
                session.UserId);

        ApplyPromotionEvaluation(session, result);
    }

    // Ghi kết quả PromotionEngine vào session (giống CheckoutService lúc tạo session)
    public static void ApplyPromotionEvaluation(
        CheckoutSession session,
        UserAppliedPromotionEvaluationResult result)
    {
        var evaluation = result.Evaluation;

        foreach (var item in session.CheckoutItems)
        {
            var itemPromotion = evaluation.Items
                .FirstOrDefault(x => x.ProductVariantId == item.ProductVariantId);

            var discountAmount = itemPromotion?.DiscountAmount ?? 0m;

            item.DiscountAmount = discountAmount;
            item.Promotions = itemPromotion?.Promotions ?? [];
            item.CheckoutItemGifted = CheckoutPricing.BuildGiftedItems(
                itemPromotion?.Promotions.SelectMany(x => x.Rewards));
            item.PromotionTotalUnitPrice =
                item.UnitPrice * item.Quantity - discountAmount;
        }

        session.AutoPromotions = result.AutoPromotions;
        session.DiscountOnTotal =
            CheckoutPricing.RoundDiscount(evaluation.TotalDiscountAmount, session.Currency);
        session.OrderGifted = CheckoutPricing.BuildGiftedItems(evaluation.OrderRewards);
        session.TotalOrderSubtotal =
            session.CheckoutItems.Sum(x => x.UnitPrice * x.Quantity);

        // Dùng lại khi tính reward shipping theo item
        session.LastPromotionEvaluation = evaluation;
    }

    // Voucher/coupon mới thêm qua UserAppliedPromotions (reconcile) -> implementations
    private static void SyncUserAppliedImplementations(
        CheckoutSession session)
    {
        foreach (var applied in session.UserAppliedPromotions ?? [])
        {
            var exists = session.UserAppliedImplementations.Any(x =>
                (applied.VoucherId.HasValue && x.VoucherId == applied.VoucherId) ||
                (applied.CouponId.HasValue && x.CouponId == applied.CouponId));

            if (!exists &&
                (applied.VoucherId.HasValue || applied.CouponId.HasValue))
            {
                session.UserAppliedImplementations.Add(new PromotionImplementation
                {
                    VoucherId = applied.VoucherId,
                    CouponId = applied.CouponId
                });
            }
        }
    }

    // =========================================================
    // SHIPPING
    // =========================================================

    // Chạy lại allocation -> parcel -> shipment -> rate -> tối ưu cho toàn bộ item
    private async Task RebuildShippingOptionsAsync(
        CheckoutSession session)
    {
        // Method user đang chọn theo từng item, để giữ lại nếu vẫn khả dụng
        var preferredMethods = session.Shipments
            .ToDictionary(
                x => x.ProductVariantId,
                x => x.ShippingMethods.FirstOrDefault(m => m.IsSelected)?.Method);

        // s15v CC1a: giao tận nơi hoặc nhận tại cửa hàng (ICheckoutShippingPlanner, một chỗ với đặt đơn)
        var planned = await _planner.BuildAsync(session, ToOrderItems(session));
        var options = planned.Plan.ItemOptions;
        session.PickupStore = planned.PickupStore;

        session.Shipments = options
            .Select(x => new CheckoutShipmentCache
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity,
                IsSplitShipment = x.IsSplitShipment,
                Shipments = x.Shipments,
                ShippingMethods = x.ShippingMethods
            })
            .ToList();

        foreach (var shipment in session.Shipments)
        {
            foreach (var method in shipment.ShippingMethods)
            {
                method.IsSelected =
                    preferredMethods.GetValueOrDefault(shipment.ProductVariantId)
                    == method.Method;
            }
        }

        session.ShippingRateCalculatedAt = DateTime.UtcNow;
    }

    // Áp reward shipping, chọn method (giữ lựa chọn cũ), tính phí ship + giảm phí ship
    private async Task RecalculateShippingFeesAsync(
        CheckoutSession session)
    {
        var defaultMethod = (await _shipmentMethodRepository.GetAllAsync())
            .Where(x => x.IsActive && x.IsDefault)
            .OrderBy(x => x.Id)
            .FirstOrDefault();

        foreach (var shipment in session.Shipments)
        {
            CheckoutPricing.ApplyShippingPromotions(
                shipment.ProductVariantId,
                shipment.ShippingMethods,
                session.LastPromotionEvaluation);

            CheckoutPricing.SelectShippingMethod(
                shipment.ProductVariantId,
                shipment.ShippingMethods,
                shipment.ShippingMethods.FirstOrDefault(x => x.IsSelected)?.Method,
                defaultMethod?.ShipmentMethodType);
        }

        var (shippingFee, shippingDiscount) =
            CheckoutPricing.CalculateSelectedShippingFee(
                session.Shipments
                    .Select(x => (x.ProductVariantId, x.ShippingMethods)),
                session.LastPromotionEvaluation,
                session.Currency);

        session.TotalShippingFee = shippingFee;
        session.DiscountShippingFee = shippingDiscount;
    }

    // =========================================================
    // PAYMENT
    // =========================================================

    // =========================================================
    // TOTAL
    // =========================================================

    // s15q: điểm áp sau khuyến mại / voucher → kẹp lại số điểm theo tiền hàng sau giảm giá mới (đổi voucher, đổi hàng)
    internal static void RecalculateTotal(
        CheckoutSession session)
    {
        if (session.LoyaltyTerms is { } terms)
        {
            session.LoyaltyPoints = LoyaltyRedeemRules.Clamp(
                session.LoyaltyPoints, CheckoutPricing.GoodsAmount(session.TotalOrderSubtotal, session.DiscountOnTotal, session.AddOnAmount), terms);
            session.LoyaltyDiscountAmount = CurrencyPrecision.Round(LoyaltyRedeemRules.Discount(session.LoyaltyPoints, terms), session.Currency);
            if (session.LoyaltyPoints == 0)
                session.LoyaltyTerms = null;
        }
        else
        {
            session.LoyaltyPoints = 0;
            session.LoyaltyDiscountAmount = 0m;
        }

        session.TotalPromotionAppliedOrderPrice =
            CheckoutPricing.CalculateOrderTotal(
                session.TotalOrderSubtotal,
                session.DiscountOnTotal,
                session.AddOnAmount,
                session.LoyaltyDiscountAmount,
                session.TotalShippingFee,
                session.DiscountShippingFee,
                session.Currency);
    }

    private static List<OrderItemDto> ToOrderItems(
        CheckoutSession session)
    {
        return session.CheckoutItems
            .Select(x => new OrderItemDto
            {
                ProductVariantId = x.ProductVariantId,
                Quantity = x.Quantity,
                PackagingAddOnIds = CheckoutPricing.PackagingAddOnIds(x.AddOns)
            })
            .ToList();
    }
}
