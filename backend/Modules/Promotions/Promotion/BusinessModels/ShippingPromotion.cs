public class ShippingPromotion
{
    public bool IsFreeShipping{set;get;}
    public decimal? ShippingFee{set;get;}
    public decimal? DiscountOnShippingFee{set;get;}
    public decimal? MaxDiscountShippingFee{set;get;}
    public decimal? CalculatedShippingFee{set;get;}
}