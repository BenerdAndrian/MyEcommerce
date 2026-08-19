using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

//lưu lịch sử thanh toán của 1 đơn hàng
[Table("PaymentTransactions")]
public class PaymentTransaction
{
    [Key]
    public int PaymentTransactionId { get; set; }

    public int PaymentId { get; set; }

    [ForeignKey(nameof(PaymentId))]
    public virtual Payment Payment { get; set; } = null!;

    public PaymentStatus PaymentStatus { get; set; }

    public decimal Amount { get; set; }

    public string? ProviderTransactionId { get; set; }

    public DateTime CreatedAt { get; set; }
}