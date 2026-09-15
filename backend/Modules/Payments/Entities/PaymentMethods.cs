using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

//các cách thanh toán: COD,bank transfer, credit/debit, ewallet
//ko crud bậy vì ko có code xử lý 
namespace es
{
    [Table("PaymentMethods")]
    public class PaymentMethods : Entity
    {
        
        [Required]
        [StringLength(100)]
        public string PaymentName{set;get;} =null!;
        public string PaymentCode{set;get;} = null!;
        public PaymentMethodType PaymentMethodType{set;get;}
        public bool isActive{set;get;}
    }
}