using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Warehouse")]
    public class Warehouse
    {
        [Key]
        public int WarehouseID{set;get;}

        public string WarehouseName{set;get;}
        
        [Required]
        public string WarehouseAddress{set;get;}
       
    }
}