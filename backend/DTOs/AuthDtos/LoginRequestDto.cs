using System.ComponentModel.DataAnnotations;
using Castle.Components.DictionaryAdapter;

public class LoginRequestDto
{
    [Required]
    [StringLength(100,MinimumLength = 1)]
    public string Username{set;get;} =null!;
    [Required]
    public string Password{set;get;} = null!;
   
}