using System.ComponentModel.DataAnnotations;

public class UpdateMyProfileDto //for user
{
        [StringLength(100)]
        public string UserName{set;get;}
        [EmailAddress]
        public string Email{set;get;}
        
}