using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

 //bảng đại diện cho trạng thái thanh toán hiện tại của 1 đơn hàng
namespace es
{
   
    [Table("Payments")]
    public class Payment : Entity
    {
       
        public int PaymentMethodId{set;get;}
        [ForeignKey(nameof(PaymentMethodId))]
        public virtual PaymentMethods PaymentMethods{set;get;} = null!;
        public string? ProviderTransactionId{set;get;} = null!;
        // Concurrency token: IPN thành công và job hủy đơn quá hạn chạy đồng thời thì bên ghi sau
        // nhận DbUpdateConcurrencyException thay vì ghi đè trạng thái (mất dấu tiền đã thu)
        [ConcurrencyCheck]
        public PaymentStatus PaymentStatus{set;get;}
        public int OrderId{set;get;}
        // null = payment của đơn hàng; có giá trị = khoản thu thêm của after-sale (không đổi trạng thái đơn)
        public int? AfterSaleId{set;get;}
        public PaymentPurpose Purpose{set;get;} = PaymentPurpose.Order;
        public virtual Order Orders{set;get;}=null!;
        public decimal Amount{set;get;}
        public DateTime? PaidAt{set;get;}
        public DateTime CreatedAt{set;get;}

        // Đối soát QueryDR trước khi hủy đơn quá hạn (policy 19). VNPay trả lời chưa chắc chắn
        // (timeout, sai chữ ký, mã chưa rõ) → không hủy mù: đếm lần thử, hẹn lần sau (backoff có trần),
        // đủ số lần thì đánh dấu cần admin xem (api/admin/payments/vnpay/reconciliation).
        public int ReconcileAttempts{set;get;}
        public DateTime? NextReconcileAt{set;get;}
        [MaxLength(200)]
        public string? LastReconcileResult{set;get;}
        public DateTime? ReconcileReviewRequiredAt{set;get;}
        

    }
}