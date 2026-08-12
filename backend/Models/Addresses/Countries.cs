using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Countries")]
    public class Countries
    {
        [Key]
        public int CountryId{set;get;}
        public string CountryName{set;get;} = null!;
    }
}