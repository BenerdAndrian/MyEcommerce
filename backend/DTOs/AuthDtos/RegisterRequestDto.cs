using System.ComponentModel.DataAnnotations;
using Castle.Components.DictionaryAdapter;

public class RegisterRequestDto
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Username { set; get; } =null!;
    
    [Required]
    [StringLength(100, MinimumLength = 7, ErrorMessage = "Mật khẩu phải có ít nhất 7 ký tự")]
    [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).+$", ErrorMessage = "Mật khẩu phải chứa chữ thường, chữ số, ít nhất 1 ký tự in hoa và 1 ký tự đặc biệt.")]
    public string Password { set; get; } =null!;

    [EmailAddress]
    public string Email{set;get;} = null!;
}