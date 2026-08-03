using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Castle.Components.DictionaryAdapter;
using es;

public class UserResponseDto
{
     public int UserID{set;get;}
        [StringLength(100)]
        public string UserName{set;get;}
        [StringLength(100)]
        public string Email{set;get;}

        [StringLength(100,MinimumLength = 7)]
        public string HashedPassword{set;get;}
        public int RoleID{set;get;}

        [ForeignKey("RoleID")]
        public virtual Role role{set;get;}
}