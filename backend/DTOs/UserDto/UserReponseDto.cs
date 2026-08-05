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
        [EmailAddress]
        public string Email{set;get;}

        public int RoleID{set;get;}

}