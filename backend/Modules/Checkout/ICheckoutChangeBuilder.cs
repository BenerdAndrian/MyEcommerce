public interface ICheckoutChangeBuilder
{
    CheckoutChange Build(ProductChange change);

    CheckoutChange Build(PackagingChange change);

    CheckoutChange Build(InventoryChange change);

    CheckoutChange Build(PromotionChange change);

    CheckoutChange Build(VoucherChange change);

    CheckoutChange Build(CouponChange change);

    CheckoutChange Build(WarehouseChange change);

    CheckoutChange Build(AddressChange change);

    CheckoutChange Build(ShippingChange change);

    CheckoutChange Build(PaymentChange change);
}