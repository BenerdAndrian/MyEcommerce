using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.SqlClient;
using ef;

namespace es
{
    // Mỗi (variant, kho) đúng 1 dòng tồn: nhập hàng / nhập lại hàng trả tạo dòng khi thiếu → 2 request đồng
    // thời không được tạo 2 dòng (GetStockAsync lấy dòng nào cũng sai)
    [Table("Stock")]
    [Microsoft.EntityFrameworkCore.Index(nameof(ProductVariantID), nameof(WarehouseID), IsUnique = true)]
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