public class AfterSaleImages : IImageEntity
{
    public int AfterSaleId{set;get;}
    public virtual AfterSales AfterSale{set;get;}=null!;
}