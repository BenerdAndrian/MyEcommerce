public class CheckoutCalculationService
{
    private readonly IProductVariantService _productVariantService;
    private readonly IPromotionService _promotionService;
    private readonly IVoucherService _voucherService;
    private readonly ICouponService _couponService;
    private readonly IWarehouseService _warehouseService;
    private readonly IPackagingService _packagingService;
    private readonly IShippingService _shippingService;

    public CheckoutCalculationService(
        IProductVariantService productVariantService,
        IPromotionService promotionService,
        IVoucherService voucherService,
        ICouponService couponService,
        IWarehouseService warehouseService,
        IPackagingService packagingService,
        IShippingService shippingService)
    {
        _productVariantService = productVariantService;
        _promotionService = promotionService;
        _voucherService = voucherService;
        _couponService = couponService;
        _warehouseService = warehouseService;
        _packagingService = packagingService;
        _shippingService = shippingService;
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

        var changes = reconcileResult.Changes ?? [];

        // Không có thay đổi -> không cần rebuild
        if (changes.Count == 0)
        {
            session.CheckoutSessionStatus =
                CheckoutSessionStatus.Active;

            return session;
        }

        var impact = ResolveImpact(changes);

        // =====================================================
        // 1. PRODUCT
        // =====================================================
        //
        // Product là source data của nhiều bước phía sau.
        // Nếu product thay đổi -> refresh trước.
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Product))
        {
            await RebuildProductsAsync(session, changes);
        }

        // =====================================================
        // 2. PROMOTION
        // =====================================================
        //
        // Promotion phụ thuộc vào product/item/subtotal.
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Promotion))
        {
            await RebuildPromotionsAsync(session);
        }

        // =====================================================
        // 3. VOUCHER / COUPON
        // =====================================================
        //
        // Voucher và Coupon đều nằm trong
        // UserAppliedPromotions.
        //
        // Không nên để:
        //
        // VoucherService -> gán list
        // CouponService  -> gán lại list
        //
        // vì có thể làm mất dữ liệu của nhau.
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Voucher) ||
            impact.HasFlag(CheckoutRebuildImpact.Coupon))
        {
            await RebuildUserAppliedPromotionsAsync(session);
        }

        // =====================================================
        // 4. PRICING
        // =====================================================
        //
        // Pricing phải chạy sau:
        //
        // Product
        // Promotion
        // Voucher
        // Coupon
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Pricing))
        {
            await RecalculatePricingAsync(session);
        }

        // =====================================================
        // 5. ALLOCATION
        // =====================================================
        //
        // Allocation phụ thuộc vào:
        //
        // Product
        // Quantity
        // UserAddress
        // Warehouse stock
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Allocation))
        {
            await RecalculateAllocationAsync(session);
        }

        // =====================================================
        // 6. PARCEL
        // =====================================================
        //
        // Parcel phụ thuộc vào allocation.
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Parcel))
        {
            await RecalculateParcelsAsync(session);
        }

        // =====================================================
        // 7. SHIPMENT
        // =====================================================
        //
        // Shipment phụ thuộc vào parcel.
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Shipment))
        {
            await RecalculateShipmentsAsync(session);
        }

        // =====================================================
        // 8. SHIPPING
        // =====================================================
        //
        // Shipping phụ thuộc vào:
        //
        // Address
        // Shipping method
        // Shipment
        // Parcel
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Shipping))
        {
            await RecalculateShippingAsync(session);
        }

        // =====================================================
        // 9. TOTAL
        // =====================================================
        //
        // Total luôn chạy cuối cùng.
        //
        if (impact.HasFlag(CheckoutRebuildImpact.Total))
        {
            RecalculateTotal(session);
        }

        // =====================================================
        // FINAL STATE
        // =====================================================

        // Changes là kết quả của một lần reconcile,
        // không nên trở thành state lâu dài của CheckoutSession.
        //
        // Nếu CheckoutSession của bạn vẫn có property Changes
        // và bạn thực sự muốn lưu tạm thì có thể dùng:
        //
        // session.Changes = changes;

        session.CheckoutSessionStatus =
            CheckoutSessionStatus.Ready;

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
                // -------------------------------------------------
                // PRODUCT PRICE
                // -------------------------------------------------

                CheckoutChangeType.PriceChanged =>
                    CheckoutRebuildImpact.Product |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Voucher |
                    CheckoutRebuildImpact.Coupon |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // PRODUCT UNAVAILABLE
                // -------------------------------------------------

                CheckoutChangeType.ProductUnavailable =>
                    CheckoutRebuildImpact.Product |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Voucher |
                    CheckoutRebuildImpact.Coupon |
                    CheckoutRebuildImpact.Allocation |
                    CheckoutRebuildImpact.Parcel |
                    CheckoutRebuildImpact.Shipment |
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // STOCK
                // -------------------------------------------------

                CheckoutChangeType.StockChanged =>
                    CheckoutRebuildImpact.Allocation |
                    CheckoutRebuildImpact.Parcel |
                    CheckoutRebuildImpact.Shipment |
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // PRODUCT DATA
                // -------------------------------------------------

                CheckoutChangeType.ProductDataChanged =>
                    CheckoutRebuildImpact.Product,

                // -------------------------------------------------
                // PROMOTION
                // -------------------------------------------------

                CheckoutChangeType.PromotionChanged or
                CheckoutChangeType.PromotionExpired or
                CheckoutChangeType.PromotionUnavailable =>
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // VOUCHER
                // -------------------------------------------------

                CheckoutChangeType.VoucherExpired or
                CheckoutChangeType.VoucherUnavailable =>
                    CheckoutRebuildImpact.Voucher |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // COUPON
                // -------------------------------------------------

                CheckoutChangeType.CouponExpired or
                CheckoutChangeType.CouponUnavailable =>
                    CheckoutRebuildImpact.Coupon |
                    CheckoutRebuildImpact.Promotion |
                    CheckoutRebuildImpact.Pricing |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // PACKAGING
                // -------------------------------------------------

                CheckoutChangeType.PackagingChanged =>
                    CheckoutRebuildImpact.Allocation |
                    CheckoutRebuildImpact.Parcel |
                    CheckoutRebuildImpact.Shipment |
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // WAREHOUSE
                // -------------------------------------------------

                CheckoutChangeType.WarehouseChanged or
                CheckoutChangeType.WarehouseUnavailable =>
                    CheckoutRebuildImpact.Allocation |
                    CheckoutRebuildImpact.Parcel |
                    CheckoutRebuildImpact.Shipment |
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // ADDRESS
                // -------------------------------------------------

                CheckoutChangeType.AddressUnavailable =>
                    CheckoutRebuildImpact.Allocation |
                    CheckoutRebuildImpact.Parcel |
                    CheckoutRebuildImpact.Shipment |
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // SHIPPING
                // -------------------------------------------------

                CheckoutChangeType.ShippingFeeChanged =>
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                CheckoutChangeType.ShippingMethodUnavailable =>
                    CheckoutRebuildImpact.Shipping |
                    CheckoutRebuildImpact.Total,

                // -------------------------------------------------
                // PAYMENT
                // -------------------------------------------------

                CheckoutChangeType.PaymentMethodUnavailable =>
                    CheckoutRebuildImpact.Payment,

                // -------------------------------------------------
                // DEFAULT
                // -------------------------------------------------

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
            UserRankId = session.UserRankId,

            OrderSubtotal = session.TotalOrderSubtotal
        };

        session.Promotions =
            await _promotionService
                .CalculatePromotionsAsync(input);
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
        UserAddressId = session.UserAddressId,

        Items = session.CheckoutItems
            .Select(x => new CalculationItem
            {
                ProductVariantId = x.ProductVariantId,
                ProductId = x.ProductId,
                CategoryId = x.CategoryId,
                TagIds = x.TagIds,
                Quantity = x.Quantity,
                UnitPrice = x.UnitPrice
            })
            .ToList()
    };

    var shipments =
        await _warehouseService
            .CalculateAllocationAsync(input);

    session.Shipments =
        MapToCheckoutShipments(shipments);
}

    // =========================================================
    // PARCEL
    // =========================================================

    private async Task RecalculateParcelsAsync(
        CheckoutSession session)
    {
        var input = new ParcelCalculationInput
        {
            Shipments = session.Shipments
        };

        session.Shipments =
            await _packagingService
                .CalculateParcelsAsync(input);
    }


    // =========================================================
    // SHIPMENT
    // =========================================================

    private async Task RecalculateShipmentsAsync(
        CheckoutSession session)
    {
        var input = new ShipmentCalculationInput
        {
            UserAddressId = session.UserAddressId,
            ShippingMethodId = session.ShippingMethodId,
            Shipments = session.Shipments
        };

        session.Shipments =
            await _shippingService
                .CalculateShipmentsAsync(input);
    }


    // =========================================================
    // SHIPPING
    // =========================================================

    private async Task RecalculateShippingAsync(
        CheckoutSession session)
    {
        var input = new ShippingCalculationInput
        {
            UserAddressId = session.UserAddressId,

            ShippingMethodId =
                session.ShippingMethodId,

            Shipments =
                session.Shipments
        };

        var result =
            await _shippingService
                .CalculateShippingAsync(input);

        session.TotalShippingFee =
            result.TotalShippingFee;

        session.DiscountShippingFee =
            result.DiscountShippingFee;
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
}