using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Provinces")]
    public class Province
    {
        [Key]
        public int ProvinceId{set;get;}
        public int CountryId{set;get;}
        public Countries Countries{set;get;}=null!;
        public string FullName{set;get;}=null!;
        
        public ICollection<Ward> Wards {set;get;} = new List<Ward>();
    }
}