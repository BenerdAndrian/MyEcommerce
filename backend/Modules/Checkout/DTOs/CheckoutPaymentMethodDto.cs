public class CheckoutPaymentMethodDto
{
    public int PaymentMethodId { get; set; }
    public string Name { get; set; } = null!;

    public string Code { get; set; } = null!;

    public bool IsOnline { get; set; }

    // Thanh toán khi nhận hàng (design/cod.md)
    public bool IsCod { get; set; }

    public bool IsAvailable { get; set; }
    public bool IsDefault { get; set; }

    // Vì sao không dùng được (COD: vượt hạn mức, kiện đi hãng không thu hộ, đã bị tắt vì không nhận hàng…); null = dùng được
    public string? UnavailableReason { get; set; }
}
