using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;
using Microsoft.EntityFrameworkCore;

//các cách thanh toán
//     Standard = 1,      // Giao hàng tiêu chuẩn
//     Express = 2,       // Giao hàng nhanh
//     SameDay = 3,      // Giao trong ngày
//     Pickup = 4         // Nhận tại cửa hàng

namespace es
{
    [Table("ShippingMethods")]
    public class ShippingMethod
    {
        [Key]
        public int ShipmentMethodId { set; get; }
        [Required]
        [StringLength(100)]
        public string Name { set; get; } = null!;
        public string Description{set;get;} = null!;
        public decimal BaseFee{set;get;}
    
        public int EstimatedMinDays{set;get;}
        public int EstimatedMaxDays{set;get;}
        public bool isActive{set;get;}
        }
    }
