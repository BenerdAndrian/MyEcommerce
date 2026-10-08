public class AfterSalesDto
{

    public int OrderId { get; set; }

    public AfterSaleType AfterSaleType { get; set; }

    public ReturnReason? ReturnReason { get; set; }

    public ExchangeReason? ExchangeReason { get; set; }
    public DateTime RequestedAt{set;get;}


}