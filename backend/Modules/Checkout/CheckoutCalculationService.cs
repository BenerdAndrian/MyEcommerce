using AutoMapper;
using es;

public class CheckoutCalculationService
{
    private readonly IProductVariantService _productVariantService;
    private readonly IPromotionService _promotionService;
    private readonly IVoucherService _voucherService;
    private readonly ICouponService _couponService;
    private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IWarehouseService _warehouseService;
     private readonly IShippingCalculationService _shippingCalculationService;
    private readonly IShippingRateService _shippingRateService;
    private readonly IShippingMethodAvailabilityService _shippingMethodAvailabilityService;
    private readonly ISuperFastShippingService _superfastShippingService;
    private readonly IShippingOptionService _shippingOptionService;
    
    private readonly IMapper _mapper;
    public CheckoutCalculationService(
        IProductVariantService productVariantService,
        IPromotionService promotionService,
        IVoucherService voucherService,
        ICouponService couponService,
        IWarehouseService warehouseService,
        IShippingRateService shippingRateService)
    {
        _productVariantService = productVariantService;
        _promotionService = promotionService;
        _voucherService = voucherService;
        _couponService = couponService;
        _warehouseService = warehouseService;
        _shippingRateService = shippingRateService;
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

    // Không có thay đổi
    if (changes.Count == 0)
    {
        session.CheckoutSessionStatus =
            CheckoutSessionStatus.Active;

        return session;
    }

    var impact = ResolveImpact(changes);

    // =========================================================
    // 1. PRODUCT
    // =========================================================

    if (impact.HasFlag(CheckoutRebuildImpact.Product))
    {
        await RebuildProductsAsync(
            session,
            changes);

        RecalculateSubtotal(session);
    }

    // =========================================================
    // 2. PROMOTION
    // =========================================================

    if (impact.HasFlag(CheckoutRebuildImpact.Promotion))
    {
        await RebuildPromotionsAsync(session);
    }

    // =========================================================
    // 3. VOUCHER / COUPON
    // =========================================================

    if (impact.HasFlag(CheckoutRebuildImpact.Voucher) ||
        impact.HasFlag(CheckoutRebuildImpact.Coupon))
    {
        await RebuildUserAppliedPromotionsAsync(session);
    }

    // =========================================================
    // 4. PRICING
    // =========================================================

    if (impact.HasFlag(CheckoutRebuildImpact.Pricing))
    {
        await RecalculatePricingAsync(session);
    }

    // =========================================================
    // 5. SHIPPING PIPELINE
    // =========================================================
    //
    // Allocation
    //     ↓
    // Parcel
    //     ↓
    // Shipment
    //     ↓
    // Shipping
    //
    // Function này tự xác định stage bắt đầu.
    //

    if (HasShippingImpact(impact))
    {
        await RebuildShippingPipelineAsync(
            session,
            impact);
    }

    // =========================================================
    // 6. PAYMENT
    // =========================================================

    if (impact.HasFlag(CheckoutRebuildImpact.Payment))
    {
        await RebuildPaymentAsync(session);
    }

    // =========================================================
    // 7. TOTAL
    // =========================================================

    if (impact.HasFlag(CheckoutRebuildImpact.Total))
    {
        RecalculateTotal(session);
    }

    // =========================================================
    // FINAL
    // =========================================================

    session.CheckoutSessionStatus =
        CheckoutSessionStatus.Active;

    return session;
}


    // =========================================================
    // RESOLVE IMPACT
    // =========================================================

    private CheckoutRebuildImpact ResolveImpact(
    List<CheckoutChange> changes)
{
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
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            CheckoutChangeType.ProductDataChanged =>
                CheckoutRebuildImpact.Product,

            CheckoutChangeType.StockChanged =>
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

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

            CheckoutChangeType.PackagingChanged =>
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            CheckoutChangeType.WarehouseChanged or
            CheckoutChangeType.WarehouseUnavailable =>
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            CheckoutChangeType.AddressChanged or
            CheckoutChangeType.AddressUnavailable =>
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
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

        var result =
            await _productVariantService
                .GetCheckoutProductUpdatesAsync(productVariantIds);

        ApplyProductUpdates(
            session,
            result);
    }


    private void ApplyProductUpdates(
    CheckoutSession session,
    List<CheckoutProductUpdate> updates)
{
    var updateDict = updates
        .ToDictionary(x => x.ProductVariantId);

    foreach (var item in session.CheckoutItems)
    {
        if (!updateDict.TryGetValue(
                item.ProductVariantId,
                out var update))
            continue;

        item.ProductId = update.ProductId;
        item.ProductName = update.ProductName;
        item.SKU = update.SKU;
        item.UnitPrice = update.UnitPrice;
        item.IsRequiredSeparateParcel =
            update.IsRequiredSeparateParcel;
        item.OptionValues = update.OptionValues;
        item.PrimaryProductImage =
            update.PrimaryProductImage;
    }
}


    // =========================================================
    // PROMOTION
    // =========================================================

    private async Task RebuildPromotionsAsync(
        CheckoutSession session)
    {
        var input = new PromotionCalculationInput
        {
            Items = session.CheckoutItems,

            // Nếu CheckoutSession của bạn có UserRankId
            // thì giữ property này.
            UserRankId = session.rank,

            OrderSubtotal = session.TotalOrderSubtotal
        };

        session.Promotions =
            await _promotionService
                .CalculatePromotionsAsync(input);
    }

private static bool HasShippingImpact(
    CheckoutRebuildImpact impact)
{
    return
        impact.HasFlag(CheckoutRebuildImpact.Allocation) ||
        impact.HasFlag(CheckoutRebuildImpact.Parcel) ||
        impact.HasFlag(CheckoutRebuildImpact.Shipment) ||
        impact.HasFlag(CheckoutRebuildImpact.Shipping);
}

private async Task RebuildShippingPipelineAsync(
    CheckoutSession session,
    CheckoutRebuildImpact impact)
{
    // =========================================================
    // ALLOCATION
    // =========================================================
    //
    // Nếu Allocation stale:
    //
    // Allocation
    //     ↓
    // Parcel
    //     ↓
    // Shipment
    //     ↓
    // Shipping
    //

    if (impact.HasFlag(CheckoutRebuildImpact.Allocation))
    {
        await RecalculateAllocationAsync(session);

        await RecalculateParcelsAsync(session);

        await RecalculateShipmentsAsync(session);

        await RecalculateShippingAsync(session);

        return;
    }

    // =========================================================
    // PARCEL
    // =========================================================
    //
    // Allocation còn valid.
    //
    // Parcel
    //     ↓
    // Shipment
    //     ↓
    // Shipping
    //

    if (impact.HasFlag(CheckoutRebuildImpact.Parcel))
    {
        await RecalculateParcelsAsync(session);

        await RecalculateShipmentsAsync(session);

        await RecalculateShippingAsync(session);

        return;
    }

    // =========================================================
    // SHIPMENT
    // =========================================================
    //
    // Allocation + Parcel còn valid.
    //
    // Shipment
    //     ↓
    // Shipping
    //

    if (impact.HasFlag(CheckoutRebuildImpact.Shipment))
    {
        await RecalculateShipmentsAsync(session);

        await RecalculateShippingAsync(session);

        return;
    }

    // =========================================================
    // SHIPPING
    // =========================================================
    //
    // Allocation + Parcel + Shipment còn valid.
    //
    // Chỉ tính lại:
    //
    // Shipping
    //

    if (impact.HasFlag(CheckoutRebuildImpact.Shipping))
    {
        await RecalculateShippingAsync(session);
    }
}
    // =========================================================
    // VOUCHER + COUPON
    // =========================================================

    private async Task RebuildUserAppliedPromotionsAsync(
        CheckoutSession session)
    {
        var currentPromotions =
            session.UserAppliedPromotions ?? [];

        var voucherIds = currentPromotions
            .Where(x => x.VoucherId.HasValue)
            .Select(x => x.VoucherId!.Value)
            .Distinct()
            .ToList();

        var couponIds = currentPromotions
            .Where(x => x.CouponId.HasValue)
            .Select(x => x.CouponId!.Value)
            .Distinct()
            .ToList();

        var result = new List<UserAppliedPromotionCache>();

        // -----------------------------------------------------
        // VOUCHER
        // -----------------------------------------------------

        if (voucherIds.Count > 0)
        { 
            var vouchers =
                await _voucherService
                    .RecalculateCheckoutVouchersAsync(
                        voucherIds,
                        session);

            result.AddRange(vouchers);
        }

        // -----------------------------------------------------
        // COUPON
        // -----------------------------------------------------

        if (couponIds.Count > 0)
        {
            var coupons =
                await _couponService
                    .RecalculateCheckoutCouponsAsync(
                        couponIds,
                        session);

            result.AddRange(coupons);
        }

        session.UserAppliedPromotions = result;
    }


    // =========================================================
    // PRICING
    // =========================================================

    private async Task RecalculatePricingAsync(
        CheckoutSession session)
    {
        await _promotionService
            .RecalculatePricingAsync(
                session.CheckoutItems,
                session.Promotions ?? [],
                session.UserAppliedPromotions ?? []);

        // Sau khi service tính từng item/order discount,
        // cập nhật tổng subtotal.
        session.TotalOrderSubtotal =
            session.CheckoutItems.Sum(
                x => x.UnitPrice * x.Quantity);
    }


    // =========================================================
    // ALLOCATION
    // =========================================================

   private async Task RecalculateAllocationAsync(
    CheckoutSession session)
{
    var input = new AllocationCalculationInput
    {
        UserAddressId = session.UserAddress.Id,

        Items = session.CheckoutItems
            .Select(x => new CheckoutItem
            {
                ProductVariantId = x.ProductVariantId,
                ProductId = x.ProductId,
                CategoryId = x.CategoryId,
                TagId = x.TagId,
                Quantity = x.Quantity,
                UnitPrice = x.UnitPrice
            })
            .ToList()
    };
    var orderItems = _mapper.Map<List<OrderItemDto>>(session.CheckoutItems);
    var shipments =
        await _shippingOptionService
            .GetItemShippingOptionsAsync(orderItems,session.UserAddress);

    session.Shipments =
        _mapper.Map<List<CheckoutShipmentCache>>(shipments);
}

    // =========================================================
    // PARCEL
    // =========================================================

    private async Task RecalculateParcelsAsync(
    CheckoutSession session)
{
    var classifiedShipments =
        await _shippingMethodIntegrationCalculationService
            .ShipmentClassified(
                session.WarehouseAllocations,
                session.UserAddress);

    var parcelFulfillment =
        await _parcelFulfillmentService
            .IntegrateParcelSpecs(
                classifiedShipments);

    session.Parcels =
        MapParcelsToCheckoutCache(
            parcelFulfillment);
}


    // =========================================================
    // SHIPMENT
    // =========================================================

    private async Task RecalculateShipmentsAsync(
    CheckoutSession session)
{
    var shipmentFulfillment =
        FulfillShipments(
            session.Parcels);

    session.Shipments =
        MapShipmentsToCheckoutCache(
            shipmentFulfillment);
}


    // =========================================================
    // SHIPPING
    // =========================================================

    private async Task RecalculateShippingAsync(
    CheckoutSession session)
{
    // =========================================================
    // 1. GET SHIPPING RATES
    // =========================================================

    var fulfillments = _mapper.Map<List<List<FulfillmentShipments>>>(session.Shipments);
    var shippingRates =
        await _shippingRateService
            .GetShippingRatesAsync(
                fulfillments,
                session.UserAddress);

    // =========================================================
    // 2. OPTIMIZE SHIPMENT
    // =========================================================

    var optimizedShipments =
        await _shippingAllocationService.FindBestShipmentSolutionAsync(
            shippingRates,
            session.UserAddress);

    // =========================================================
    // 3. OPTIMIZE ALLOCATION
    // =========================================================

    var bestAllocation =
        _shippingCalculationService
            .GetBestAllocation(
                optimizedShipments);

    // =========================================================
    // 4. SHIPMENT-CENTRIC
    //    ->
    //    ITEM-CENTRIC
    // =========================================================

    var itemShippingOptions =
        _shippingMethodAvailabilityService
            .GetItemShippingOptions(
                bestAllocation);

    // =========================================================
    // 5. SUPER FAST
    // =========================================================

    var superFastOptions =
        await _superfastShippingService
            .GetSuperFastOptionsAsync(
                session.CheckoutItems
                    .Select(x => new OrderItemDto
                    {
                        ProductVariantId =
                            x.ProductVariantId,

                        Quantity =
                            x.Quantity
                    })
                    .ToList(),

                session.UserAddress);

    // =========================================================
    // 6. MERGE
    // =========================================================

    _shippingOptionService.MergeSuperFastOptions(
        itemShippingOptions,
        superFastOptions);

    // =========================================================
    // 7. UPDATE CHECKOUT SESSION
    // =========================================================

    session.Shipments = _mapper.Map<List<CheckoutShipmentCache>>(itemShippingOptions);

    session.TotalShippingFee =
        CalculateTotalShippingFee(
            itemShippingOptions);
}

    // =========================================================
    // TOTAL
    // =========================================================

    private void RecalculateTotal(
        CheckoutSession session)
    {
        // -----------------------------------------------------
        // ORDER TOTAL
        // -----------------------------------------------------

        session.TotalPromotionAppliedOrderPrice =
            Math.Max(
                0,
                session.TotalOrderSubtotal
                - session.DiscountOnTotal);

        // -----------------------------------------------------
        // SHIPPING
        // -----------------------------------------------------

        var shippingFee =
            Math.Max(
                0,
                session.TotalShippingFee);

        session.TotalShippingFee =
            Math.Max(
                0,
                shippingFee
                - session.DiscountShippingFee);
    }

    private decimal CalculateTotalShippingFee(List<ItemShippingOptionDto> options)
    {
        return options.Sum(x=> x.ShippingMethods.Sum(x=>x.TotalShippingFee));
    }

    private CheckoutSession RecalculateSubtotal(CheckoutSession session)
    {
        
    }
}