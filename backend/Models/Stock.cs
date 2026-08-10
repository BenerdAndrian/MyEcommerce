using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.SqlClient;
using ef;

namespace es
{
    [Table("Stock")]
    public class Stock
    {
        [Key]
        public int StockID{set;get;}
        public int ProductVariantID{set;get;}
        [ForeignKey("ProductVariantID")]
        public virtual ProductVariants ProductVariants{set;get;} = null!;
        
        public int WarehouseID{set;get;}
        [ForeignKey("WarehouseID")]
        public virtual Warehouse Warehouse{set;get;}

        public int OnHand{set;get;}
        public int ReservedQuantity{set;get;}

        public int Available  => OnHand - ReservedQuantity;
       
    }
}