public class CheckoutChange
{
    public CheckoutChangeType CheckoutChangeType{set;get;}
    public CheckoutChangeSource Source{set;get;}
    public int? ProductVariantId{set;get;}
    public int? PromotionId{set;get;}
    public int? VoucherId{set;get;}
    public int? CouponId{set;get;}
    public int? TagId{set;get;}
    public int? ProductId{set;get;}
    public int? CategoryId{set;get;}
    public object? OldValue{set;get;}=null!;
    public object? NewValue{set;get;}=null!;
    public string? Message{set;get;}

}