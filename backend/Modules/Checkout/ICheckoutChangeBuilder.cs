public interface ICheckoutChangeBuilder
{
    CheckoutChange Build(ProductVariantChange change);

    CheckoutChange Build(PackagingChange change);

    CheckoutChange Build(InventoryChange change);

    CheckoutChange Build(PromotionChange change);

    CheckoutChange Build(VoucherChange change);

    CheckoutChange Build(CouponChange change);

    CheckoutChange Build(WarehouseChange change);

    CheckoutChange Build(UserAddressChange change);

    CheckoutChange Build(ShippingChange change);

    CheckoutChange Build(PaymentChange change);
}