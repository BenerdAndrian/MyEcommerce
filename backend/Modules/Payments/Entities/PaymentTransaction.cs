using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

//lưu lịch sử thanh toán của 1 đơn hàng
[Table("PaymentTransactions")]
public class PaymentTransaction : Entity
{

    public int PaymentId { get; set; }

    [ForeignKey(nameof(PaymentId))]
    public virtual Payment Payment { get; set; } = null!;

    // Concurrency token (xem Payment.PaymentStatus): IPN lặp đồng thời chỉ 1 lần được ghi
    [ConcurrencyCheck]
    public PaymentStatus PaymentStatus { get; set; }

    public decimal Amount { get; set; }

    public string? ProviderTransactionId { get; set; }

    public DateTime CreatedAt { get; set; }
}