//lớp dùng để grouping, xác định các impact data trong checkoutSession khi một thuộc tính thay đổi
//ví dụ priceChanged -> tạo một tổ hợp các impactable property khác, nếu impact property của các change bị trùng nhau thì chỉ lấy 1 (sẽ ko bị trùng nhiều lần)
public class CheckoutChangeResolver
{
    public CheckoutRebuildImpact Resolve(
        IEnumerable<CheckoutChange> changes)
    {
        var impact = CheckoutRebuildImpact.None;

        foreach (var change in changes)
        {
            impact |= Resolve(change.CheckoutChangeType);
        }

        return impact;
    }

    private CheckoutRebuildImpact Resolve(
        CheckoutChangeType changeType)
    {
        return changeType switch
        {
            // =========================
            // PRODUCT
            // =========================

            CheckoutChangeType.PriceChanged =>
                CheckoutRebuildImpact.Product |
                CheckoutRebuildImpact.Pricing |
                CheckoutRebuildImpact.Promotion |
                CheckoutRebuildImpact.Voucher |
                CheckoutRebuildImpact.Coupon |
                CheckoutRebuildImpact.Total,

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

            CheckoutChangeType.ProductDataChanged =>
                CheckoutRebuildImpact.Product,

            CheckoutChangeType.StockChanged =>
                CheckoutRebuildImpact.Inventory,

            // =========================
            // PACKAGING
            // =========================

            CheckoutChangeType.PackagingChanged =>
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            // =========================
            // PROMOTION
            // =========================

            CheckoutChangeType.PromotionChanged or
            CheckoutChangeType.PromotionExpired or
            CheckoutChangeType.PromotionUnavailable =>
                CheckoutRebuildImpact.Promotion |
                CheckoutRebuildImpact.Pricing |
                CheckoutRebuildImpact.Total,

            // =========================
            // VOUCHER
            // =========================

            CheckoutChangeType.VoucherExpired or
            CheckoutChangeType.VoucherUnavailable =>
                CheckoutRebuildImpact.Voucher |
                CheckoutRebuildImpact.Promotion |
                CheckoutRebuildImpact.Pricing |
                CheckoutRebuildImpact.Total,

            // =========================
            // COUPON
            // =========================

            CheckoutChangeType.CouponExpired or
            CheckoutChangeType.CouponUnavailable =>
                CheckoutRebuildImpact.Coupon |
                CheckoutRebuildImpact.Promotion |
                CheckoutRebuildImpact.Pricing |
                CheckoutRebuildImpact.Total,

            // =========================
            // WAREHOUSE
            // =========================

            CheckoutChangeType.WarehouseChanged or
            CheckoutChangeType.WarehouseUnavailable =>
                CheckoutRebuildImpact.Allocation |
                CheckoutRebuildImpact.Parcel |
                CheckoutRebuildImpact.Shipment |
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            // =========================
            // ADDRESS
            // =========================

            CheckoutChangeType.AddressUnavailable =>
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            // =========================
            // SHIPPING
            // =========================

            CheckoutChangeType.ShippingFeeChanged =>
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            CheckoutChangeType.ShippingMethodUnavailable =>
                CheckoutRebuildImpact.Shipping |
                CheckoutRebuildImpact.Total,

            // =========================
            // PAYMENT
            // =========================

            CheckoutChangeType.PaymentMethodUnavailable =>
                CheckoutRebuildImpact.Payment,

            _ => CheckoutRebuildImpact.None
        };
    }
}