using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Roles")]
    public class Role : Entity 
    {
       
        public string RoleName{set;get;} = null!;
       
    }
}