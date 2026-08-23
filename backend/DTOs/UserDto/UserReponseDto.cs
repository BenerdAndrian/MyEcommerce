using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Castle.Components.DictionaryAdapter;
using es;

public class UserResponseDto
{
        public int UserID { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;
 
        public int RoleID { get; set; }

        public string RoleName{set;get;} = null!;

}