using es;

// Tính lại checkout session (Redis) khi có thay đổi: reconcile phát hiện dữ liệu
// lệch DB, user áp/bỏ voucher-coupon, đổi địa chỉ, đổi phương thức vận chuyển.
// Promotion luôn đi qua PromotionEngine (quyết định 1); shipping đi qua
// IShippingOptionService (allocation -> parcel -> shipment -> rate -> tối ưu).
public class CheckoutCalculationService : ICheckoutCalculationService
{
    private readonly IProductVariantService _productVariantService;
    private readonly IPromotionEngine _promotionEngine;
    private readonly IShippingOptionService _shippingOptionService;
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly ICodAvailabilityPolicy _codAvailabilityPolicy;

    public CheckoutCalculationService(
        IProductVariantService productVariantService,
        IPromotionEngine promotionEngine,
        IShippingOptionService shippingOptionService,
        IShipmentMethodRepository shipmentMethodRepository,
        IPaymentMethodRepository paymentMethodRepository,
        ICodAvailabilityPolicy codAvailabilityPolicy)
    {
        _productVariantService = productVariantService;
        _promotionEngine = promotionEngine;
        _shippingOptionService = shippingOptionService;
        _shipmentMethodRepository = shipmentMethodRepository;
        _paymentMethodRepository = paymentMethodRepository;
        _codAvailabilityPolicy = codAvailabilityPolicy;
    }

    // =========================================================
    // MAIN REBUILD PIPELINE
    // =========================================================

    public async Task<CheckoutSession> RebuildAsync(
        CheckoutSession session,
        CheckoutReconcileResultDto reconcileResult)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(reconcileResult);

        var changes = reconcileResult.CheckoutChanges ?? [];

        if (changes.Count == 0)
        {
            session.CheckoutSessionStatus = CheckoutSessionStatus.Active;
            return session;
        }

        var impact = ResolveImpact(changes);

        if (impact.HasFlag(CheckoutRebuildImpact.Product))
        {
            await RebuildProductsAsync(session, changes);
        }

        if (impact.HasFlag(CheckoutRebuildImpact.Promotion) ||
            impact.HasFlag(CheckoutRebuildImpact.Voucher) ||
            impact.HasFlag(CheckoutRebuildImpact.Coupon) ||
            impact.HasFlag(CheckoutRebuildImpact.Pricing))
        {
            await RecalculatePromotionsAsync(session);
        }

        // Allocation/parcel/shipment đều tính lại trong một lần gọi shipping option
        if (impact.HasFlag(CheckoutRebuildImpact.Allocation) ||
            impact.HasFlag(CheckoutRebuildImpact.Parcel) ||
            impact.HasFlag(CheckoutRebuildImpact.Shipment))
        {
            await RebuildShippingOptionsAsync(session);
        }

        if (impact.HasFlag(CheckoutRebuildImpact.Payment))
        {
            await RebuildPaymentAsync(session);
        }

        await RecalculateShippingFeesAsync(session);

        RecalculateTotal(session);

        session.CheckoutSessionStatus = CheckoutSessionStatus.Active;

        return session;
    }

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

    private static CheckoutRebuildImpact ResolveImpact(
        List<CheckoutChange> changes)
    {
        const CheckoutRebuildImpact shippingPipeline =
            CheckoutRebuildImpact.Allocation |
            CheckoutRebuildImpact.Parcel |
            CheckoutRebuildImpact.Shipment |
            CheckoutRebuildImpact.Shipping |
            CheckoutRebuildImpact.Total;

        var impact = CheckoutRebuildImpact.None;

        foreach (var change in changes)
        {
            impact |= change.CheckoutChangeType switch
            {
                CheckoutChangeType.PriceChanged =>
                    CheckoutRebuildImpact.Product |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Voucher |
                    CheckoutRebuildImpact.Coupon |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                CheckoutChangeType.ProductUnavailable =>
                    CheckoutRebuildImpact.Product |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Voucher |
                    CheckoutRebuildImpact.Coupon |
                    CheckoutRebuildImpact.Pricing |
                    shippingPipeline,

                CheckoutChangeType.ProductDataChanged =>
                    CheckoutRebuildImpact.Product,

                CheckoutChangeType.StockChanged or
                CheckoutChangeType.PackagingChanged or
                CheckoutChangeType.WarehouseChanged or
                CheckoutChangeType.WarehouseUnavailable or
                CheckoutChangeType.AddressChanged or
                CheckoutChangeType.AddressUnavailable =>
                    shippingPipeline,

                CheckoutChangeType.PromotionChanged or
                CheckoutChangeType.PromotionExpired or
                CheckoutChangeType.PromotionUnavailable =>
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                CheckoutChangeType.VoucherExpired or
                CheckoutChangeType.VoucherUnavailable =>
                    CheckoutRebuildImpact.Voucher |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                CheckoutChangeType.CouponExpired or
                CheckoutChangeType.CouponUnavailable =>
                    CheckoutRebuildImpact.Coupon |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                CheckoutChangeType.ShippingFeeChanged or
                CheckoutChangeType.ShippingMethodUnavailable =>
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                CheckoutChangeType.PaymentMethodUnavailable =>
                    CheckoutRebuildImpact.Payment |
                    CheckoutRebuildImpact.Total,

                _ => CheckoutRebuildImpact.None
            };
        }

        return impact;
    }

    // =========================================================
    // PRODUCT
    // =========================================================

    private async Task RebuildProductsAsync(
        CheckoutSession session,
        List<CheckoutChange> changes)
    {
        var productVariantIds = changes
            .Where(x => x.ProductVariantId.HasValue)
            .Select(x => x.ProductVariantId!.Value)
            .Distinct()
            .ToList();

        if (productVariantIds.Count == 0)
            return;

        var updates =
            await _productVariantService
                .GetCheckoutProductUpdatesAsync(productVariantIds);

        var updateDict = updates.ToDictionary(x => x.ProductVariantId);

        foreach (var item in session.CheckoutItems)
        {
            if (!updateDict.TryGetValue(item.ProductVariantId, out var update))
                continue;

            item.ProductId = update.ProductId;
            item.ProductName = update.ProductName;
            item.SKU = update.SKU;
            item.UnitPrice = update.UnitPrice;
            item.IsRequiredSeparateParcel = update.IsRequiredSeparateParcel;
            item.OptionValues = update.OptionValues;
            item.PrimaryProductImage = update.PrimaryProductImage;
        }

        session.TotalOrderSubtotal =
            session.CheckoutItems.Sum(x => x.UnitPrice * x.Quantity);
    }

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
        if (session.UserAddress == null)
        {
            throw new BadRequestException(
                "Checkout chưa có địa chỉ giao hàng.");
        }

        // Method user đang chọn theo từng item, để giữ lại nếu vẫn khả dụng
        var preferredMethods = session.Shipments
            .ToDictionary(
                x => x.ProductVariantId,
                x => x.ShippingMethods.FirstOrDefault(m => m.IsSelected)?.Method);

        var options =
            await _shippingOptionService.GetItemShippingOptionsAsync(
                ToOrderItems(session),
                session.UserAddress,
                ShippingInsurance.UnitValues(session));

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

    // Phương thức thanh toán hiện tại không còn active -> chọn lại mặc định
    private async Task RebuildPaymentAsync(
        CheckoutSession session)
    {
        var paymentMethods = await _paymentMethodRepository.GetAllAsync();

        var isCodAvailable =
            _codAvailabilityPolicy.IsAvailable(session.UserAddress?.Country?.CountryCode);

        var current = paymentMethods.FirstOrDefault(x =>
            x.Id == session.PaymentMethodId &&
            x.isActive &&
            (x.PaymentMethodType != PaymentMethodType.Cod || isCodAvailable));

        if (current == null)
        {
            var defaultId =
                CheckoutPricing.GetDefaultPaymentMethodId(
                    isCodAvailable,
                    paymentMethods);

            current = paymentMethods.First(x => x.Id == defaultId);
        }

        session.PaymentMethodId = current.Id;
        session.PaymentMethodName = current.PaymentName;
        session.PaymentMethodCode = current.PaymentCode;
        session.IsOnlinePayment =
            current.PaymentMethodType == PaymentMethodType.Online;
    }

    // =========================================================
    // TOTAL
    // =========================================================

    private static void RecalculateTotal(
        CheckoutSession session)
    {
        session.TotalPromotionAppliedOrderPrice =
            CheckoutPricing.CalculateOrderTotal(
                session.TotalOrderSubtotal,
                session.DiscountOnTotal,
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
                Quantity = x.Quantity
            })
            .ToList();
    }
}
