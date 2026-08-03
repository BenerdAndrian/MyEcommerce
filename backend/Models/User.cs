using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace es
{
    [Table("User")]
    public class User
    {
        [Key]
        public int UserID{set;get;}
        [StringLength(100)]
        public string UserName{set;get;}
        [StringLength(100)]
        public string Email{set;get;}

        [StringLength(100,MinimumLength = 7)]
        public string HashedPassword{set;get;}
        public int RoleID{set;get;} = 1;

        [ForeignKey("RoleID")]
        public virtual Role role{set;get;} 
       
    }
}