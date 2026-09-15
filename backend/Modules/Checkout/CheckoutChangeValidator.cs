public class CheckoutChangeValidator : ICheckoutChangeValidator
{
    public void Validate(CheckoutChange change)
    {
        switch (change.CheckoutChangeType)
        {
            case CheckoutChangeType.PriceChanged:

                if (!change.ProductVariantId.HasValue)
                {
                    throw new InvalidOperationException(
                        "PriceChanged phải có ProductVariantId.");
                }

                if (change.VoucherId.HasValue ||
                    change.CouponId.HasValue ||
                    change.PromotionId.HasValue)
                {
                    throw new InvalidOperationException(
                        "PriceChanged không được chứa Voucher/Coupon/Promotion.");
                }

                break;


            case CheckoutChangeType.VoucherExpired:
            case CheckoutChangeType.VoucherUnavailable:

                if (!change.VoucherId.HasValue)
                {
                    throw new InvalidOperationException(
                        "Voucher change phải có VoucherId.");
                }

                break;


            case CheckoutChangeType.CouponExpired:
            case CheckoutChangeType.CouponUnavailable:

                if (!change.CouponId.HasValue)
                {
                    throw new InvalidOperationException(
                        "Coupon change phải có CouponId.");
                }

                break;


            case CheckoutChangeType.PromotionChanged:
            case CheckoutChangeType.PromotionExpired:
            case CheckoutChangeType.PromotionUnavailable:

                if (!change.PromotionId.HasValue)
                {
                    throw new InvalidOperationException(
                        "Promotion change phải có PromotionId.");
                }

                break;
        }
    }

    public void Validate(IEnumerable<CheckoutChange> changes)
    {
        foreach (var change in changes)
        {
            Validate(change);
        }
    }
}