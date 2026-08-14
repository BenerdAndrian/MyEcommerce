using System.ComponentModel.DataAnnotations.Schema;
using es;

//lưu lịch sử thanh toán của 1 đơn hàng
[Table("PaymentTransactions")]
public class PaymentTransaction
{
    public int PaymentTransactionId{set;get;}
    public int OrderId{set;get;}
    public Order Order{set;get;} = null!;
    public PaymentStatus PaymentStatus{set;get;}
    public int PaymentMethodId{set;get;}
    public PaymentMethods PaymentMethods{set;get;} = null!;
    public decimal Amount{set;get;}
    public string? ProviderTransactionId{set;get;} = null!;
    public DateTime CreatedAt{set;get;}
}