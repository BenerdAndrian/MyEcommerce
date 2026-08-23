using System.ComponentModel.DataAnnotations;

public class UpdateUserDto //for admin
{
        [StringLength(100)]
        public string UserName{set;get;} = null!;
        [EmailAddress]
        public string Email{set;get;} = null!;
        public int RoleID{set;get;}

}