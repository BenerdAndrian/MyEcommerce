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

        public string WarehouseName{set;get;}= null!; 
        
        [Required]
        public string WarehouseAddress{set;get;}= null!; 

        public int? ProvinceId {set;get;}

        public Province Provinces{set;get;}  = null!;     
    }
}