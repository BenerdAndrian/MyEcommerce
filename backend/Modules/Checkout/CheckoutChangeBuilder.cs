public class CheckoutChangeBuilder : ICheckoutChangeBuilder
{
    public CheckoutChange Build(ProductVariantChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Product,
            ProductVariantId = change.ProductVariantId,
            ProductId = change.ProductId,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(PackagingChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Packaging,
            ProductVariantId = change.ProductVariantId,
            ProductId = change.ProductId,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(InventoryChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Inventory,
            ProductVariantId = change.ProductVariantId,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(PromotionChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Promotion,
            PromotionId = change.PromotionId,
            ProductVariantId = change.ProductVariantId,
            ProductId = change.ProductId,
            CategoryId = change.CategoryId,
            TagId = change.TagId,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(VoucherChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Voucher,
            VoucherId = change.VoucherId,
            PromotionId = change.PromotionId,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(CouponChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Coupon,
            CouponId = change.CouponId,
            PromotionId = change.PromotionId,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(WarehouseChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Warehouse,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(AddressChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Address,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(ShippingChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Shipping,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }

    public CheckoutChange Build(PaymentChange change)
    {
        return new CheckoutChange
        {
            CheckoutChangeType = change.Type,
            Source = CheckoutChangeSource.Payment,
            OldValue = change.OldValue,
            NewValue = change.NewValue,
            Message = change.Message
        };
    }
}