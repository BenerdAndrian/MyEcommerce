public class PromotionEvaluateItem
{
    public int ProductVariantId{set;get;}
    public int ProductId{set;get;}
    public int CategoryId{set;get;}
    public List<int> TagIds{set;get;} = [];
    public decimal UnitPrice{set;get;}
    public int Quantity{set;get;}

}