public class PlaceOrderResultDto
{
    public int OrderId { get; set; }

    public decimal TotalAmount { get; set; }

    public string PaymentMethodCode { get; set; } = null!;

    // Thanh toán online: URL redirect sang cổng thanh toán. COD: null.
    public string? PaymentUrl { get; set; }
}
