public enum CheckoutChangeType
{
    // =========================
    // PRODUCT / ITEM
    // =========================

    PriceChanged,
    ProductUnavailable,
    ProductDataChanged,
    StockChanged,

    // Packaging
    PackagingChanged,

    // =========================
    // PROMOTION
    // =========================

    PromotionChanged,
    PromotionExpired,
    PromotionUnavailable,

    // =========================
    // VOUCHER / COUPON
    // =========================
    
    VoucherExpired,
    VoucherUnavailable,

    CouponExpired,
    CouponUnavailable,

    // =========================
    // SHIPPING
    // =========================

    ShippingFeeChanged,
    ShippingMethodUnavailable,

    // =========================
    // ADDRESS
    // =========================

    AddressUnavailable,
    AddressChanged,
    // =========================
    // PAYMENT
    // =========================

    PaymentMethodUnavailable,

    // =========================
    // WAREHOUSE
    // =========================

    WarehouseUnavailable,
    WarehouseChanged,
    None
}