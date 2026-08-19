using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

 //bảng đại diện cho trạng thái thanh toán hiện tại của 1 đơn hàng
namespace es
{
   
    [Table("Payments")]
    public class Payment
    {
        [Key]
        public int PaymentId{set;get;}
        public int PaymentMethodId{set;get;}
        [ForeignKey(nameof(PaymentMethodId))]
        public virtual PaymentMethods PaymentMethods{set;get;} = null!;
        public string? ProviderTransactionId{set;get;} = null!;
        public PaymentStatus PaymentStatus{set;get;} 
        public int OrderId{set;get;}
        public virtual Order Orders{set;get;}=null!;
        public decimal Amount{set;get;}
        public DateTime? PaidAt{set;get;}
        public DateTime CreatedAt{set;get;}
        

    }
}