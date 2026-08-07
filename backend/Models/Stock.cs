using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Stock")]
    public class Stock
    {
        [Key]
        public int StockID{set;get;}
        public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        public virtual Product Product{set;get;}
        
        public int WarehouseID{set;get;}
        [ForeignKey("WarehouseID")]
        public virtual Warehouse Warehouse{set;get;}
        
        public int ProductQuantity{set;get;}
       
    }
}