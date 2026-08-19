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

        public bool IsActive{set;get;}

        public int? ProvinceId {set;get;}

        public virtual Province Provinces{set;get;}  = null!;     
    }
}