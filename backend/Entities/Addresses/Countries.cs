using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Countries")]
    public class Countries : Entity
    {
        public string CountryName{set;get;} = null!;
        public string CountryCode{set;get;} = null!;
    }
}