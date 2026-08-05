using System.ComponentModel.DataAnnotations;

public class UpdateUserDto //for admin
{
        [StringLength(100)]
        public string UserName{set;get;}
        [EmailAddress]
        public string Email{set;get;}
        public int RoleID{set;get;}

}