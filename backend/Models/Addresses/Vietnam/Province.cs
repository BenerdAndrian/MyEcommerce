using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Provinces")]
    public class Province : Entity
    {
        [Key]
        public int ProvinceId{set;get;}
        
        public int CountryId{set;get;}
        [ForeignKey(nameof(CountryId))]
        public virtual Countries Countries{set;get;}=null!;
        public string FullName{set;get;}=null!;
        
        public virtual ICollection<Ward> Wards {set;get;} = new List<Ward>();
    }
}