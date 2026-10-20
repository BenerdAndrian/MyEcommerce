public class PlaceOrderResultDto
{
    public int OrderId { get; set; }

    public decimal TotalAmount { get; set; }

    public string PaymentMethodCode { get; set; } = null!;

    // Thanh toán online: URL redirect sang cổng thanh toán. COD: null.
    public string? PaymentUrl { get; set; }

    // Quà tặng hết hàng nên không kèm theo đơn (user s15: bỏ quà, đơn vẫn đặt); rỗng = đủ quà
    public List<string> Notes { get; set; } = [];
}
