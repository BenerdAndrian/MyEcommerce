using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Role")]
    public class Role
    {
        [Key]
        public int RoleID{set;get;}
        public string RoleName{set;get;}
       
    }
}