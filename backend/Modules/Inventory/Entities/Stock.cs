using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.SqlClient;
using ef;

namespace es
{
    [Table("Stock")]
    public class Stock : BaseEntity
    {
        
        public int ProductVariantID{set;get;}
        [ForeignKey("ProductVariantID")]
        public virtual ProductVariants ProductVariants{set;get;} = null!;
        
        public int WarehouseID{set;get;}
        [ForeignKey("WarehouseID")]
        public virtual Warehouse Warehouse{set;get;}

        // Concurrency token: 2 request giữ/xuất cùng 1 dòng tồn kho song song -> request sau
        // nhận DbUpdateConcurrencyException (409) thay vì ghi đè làm bán vượt tồn
        [ConcurrencyCheck]
        public int OnHand{set;get;}
        [ConcurrencyCheck]
        public int ReservedQuantity{set;get;}

        public int Available  => OnHand - ReservedQuantity;
       
    }
}