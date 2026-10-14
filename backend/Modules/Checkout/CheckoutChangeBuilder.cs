public class CheckoutChangeBuilder : ICheckoutChangeBuilder
{
    public CheckoutChange Build(ProductVariantChange change)
{
    return new CheckoutChange
    {
        CheckoutChangeType = (CheckoutChangeType)change.Type,
        Source = CheckoutChangeSource.Product,
        ProductVariantId = change.ProductVariantId,
        ProductId = change.ProductId,
        OldValue = change.OldValue,
        NewValue = change.NewValue,
        Message = change.Message
    };
}
  public CheckoutChange Build(
    PackagingChange change)
{
    return change.Type switch
    {
        PackagingChangeType.NotFound =>
            new CheckoutChange
            {
                CheckoutChangeType =
                    CheckoutChangeType.PackagingChanged,

                Source =
                    CheckoutChangeSource.Packaging,

                ProductVariantId =
                    change.ProductVariantId,

                OldValue =
                    change.OldValue,

                NewValue =
                    change.NewValue,

                Message =
                    change.Message
            },

        PackagingChangeType.Unavailable =>
            new CheckoutChange
            {
                CheckoutChangeType =
                    CheckoutChangeType.PackagingChanged,

                Source =
                    CheckoutChangeSource.Packaging,

                ProductVariantId =
                    change.ProductVariantId,

                OldValue =
                    change.OldValue,

                NewValue =
                    change.NewValue,

                Message =
                    change.Message
            },

        PackagingChangeType.DataChanged =>
            new CheckoutChange
            {
                CheckoutChangeType =
                    CheckoutChangeType.PackagingChanged,

                Source =
                    CheckoutChangeSource.Packaging,

                ProductVariantId =
                    change.ProductVariantId,

                OldValue =
                    change.OldValue,

                NewValue =
                    change.NewValue,

                Message =
                    change.Message
            },

        _ => throw new ArgumentOutOfRangeException()
    };
}

    public CheckoutChange Build(
    InventoryChange change)
{
    return new CheckoutChange
    {
        CheckoutChangeType =
            change.Type switch
            {
                InventoryChangeType.NotFound =>
                    CheckoutChangeType.StockChanged,

                InventoryChangeType.Unavailable =>
                    CheckoutChangeType.StockChanged,

                InventoryChangeType.StockChanged =>
                    CheckoutChangeType.StockChanged,

                _ =>
                    throw new ArgumentOutOfRangeException()
            },

        Source =
            CheckoutChangeSource.Inventory,

        ProductVariantId =
            change.ProductVariantId,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}

    public CheckoutChange Build(
    PromotionChange change)
{
    var checkoutChangeType =
        change.Type switch
        {
            PromotionChangeType.NotFound or
            PromotionChangeType.Inactive or
            PromotionChangeType.Expired or
            PromotionChangeType.UsageLimitReached =>
                CheckoutChangeType.PromotionUnavailable,

            PromotionChangeType.RuleChanged or
            PromotionChangeType.RewardChanged or
            PromotionChangeType.TargetChanged or
            PromotionChangeType.PriorityChanged or
            PromotionChangeType.StackableChanged =>
                CheckoutChangeType.PromotionChanged,

            _ =>
                CheckoutChangeType.PromotionChanged
        };

    return new CheckoutChange
    {
        CheckoutChangeType =
            checkoutChangeType,

        Source =
            CheckoutChangeSource.Promotion,

        ProductId =
            change.ProductId,

        ProductVariantId =
            change.ProductVariantId,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}

    public CheckoutChange Build(
    VoucherChange change)
{
    var checkoutChangeType =
        change.Type switch
        {
            VoucherChangeType.NotFound or
            VoucherChangeType.Inactive or
            VoucherChangeType.NotStarted or
            VoucherChangeType.Expired or
            VoucherChangeType.UsageLimitReached or
            VoucherChangeType.PromotionChanged =>
                CheckoutChangeType.VoucherUnavailable,

            _ =>
                CheckoutChangeType.VoucherUnavailable
        };

    return new CheckoutChange
    {
        CheckoutChangeType =
            checkoutChangeType,

        Source =
            CheckoutChangeSource.Voucher,

        PromotionId =
            change.PromotionId,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}

  public CheckoutChange Build(
    CouponChange change)
{
    var checkoutChangeType =
        change.Type switch
        {
            CouponChangeType.NotFound or
            CouponChangeType.Inactive or
            CouponChangeType.NotStarted or
            CouponChangeType.Expired or
            CouponChangeType.UsageLimitReached or
            CouponChangeType.PromotionChanged =>
                CheckoutChangeType.CouponUnavailable,

            _ =>
                CheckoutChangeType.CouponUnavailable
        };

    return new CheckoutChange
    {
        CheckoutChangeType =
            checkoutChangeType,

        Source =
            CheckoutChangeSource.Coupon,

        PromotionId =
            change.PromotionId,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}

   public CheckoutChange Build(
    WarehouseChange change)
{
    return new CheckoutChange
    {
        CheckoutChangeType =
            change.Type switch
            {
                WarehouseChangeType.NotFound or
                WarehouseChangeType.Inactive =>
                    CheckoutChangeType.WarehouseUnavailable,

                WarehouseChangeType.AddressChanged or
                WarehouseChangeType.NameChanged =>
                    CheckoutChangeType.WarehouseChanged,

                _ =>
                    CheckoutChangeType.None
            },

        Source =
            CheckoutChangeSource.Warehouse,

        Message =
            change.Message,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue
    };
}

  public CheckoutChange Build(
    UserAddressChange change)
{
    return new CheckoutChange
    {
        CheckoutChangeType =
            change.Type switch
            {
                UserAddressChangeType.NotFound =>
                    CheckoutChangeType.AddressUnavailable,

                UserAddressChangeType.AddressChanged or
                UserAddressChangeType.LocationChanged =>
                    CheckoutChangeType.AddressChanged,

                _ =>
                    CheckoutChangeType.None
            },

        Source =
            CheckoutChangeSource.Address,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}

    public CheckoutChange Build(
    ShippingChange change)
{
    return new CheckoutChange
    {
        CheckoutChangeType =
            change.Type switch
            {
                ShippingChangeType
                    .ShippingMethodNotFound or

                ShippingChangeType
                    .ShippingMethodUnavailable =>
                    CheckoutChangeType
                        .ShippingMethodUnavailable,

                ShippingChangeType
                    .ShippingRateChanged or

                ShippingChangeType
                    .ShippingRateExpired =>
                    CheckoutChangeType
                        .ShippingFeeChanged,

                ShippingChangeType
                    .ShippingConfigurationChanged =>
                    CheckoutChangeType
                        .ShippingFeeChanged,

                _ =>
                    CheckoutChangeType.None
            },

        Source =
            CheckoutChangeSource.Shipping,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}

    public CheckoutChange Build(
    PaymentChange change)
{
    return new CheckoutChange
    {
        CheckoutChangeType =
            change.Type switch
            {
                PaymentChangeType.NotFound or
                PaymentChangeType.Inactive =>
                    CheckoutChangeType.PaymentMethodUnavailable,

                PaymentChangeType.DataChanged =>
                    CheckoutChangeType.None,

                _ =>
                    CheckoutChangeType.None
            },

        Source =
            CheckoutChangeSource.Payment,

        OldValue =
            change.OldValue,

        NewValue =
            change.NewValue,

        Message =
            change.Message
    };
}
}