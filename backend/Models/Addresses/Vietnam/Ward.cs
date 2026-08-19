using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Wards")]
    public class Ward
    {
        [Key]
        public int WardId{set;get;}
        public int ProvinceId{set;get;}
        public virtual Province Province{set;get;}=null!;
        public string FullName{set;get;}=null!;
    }
}