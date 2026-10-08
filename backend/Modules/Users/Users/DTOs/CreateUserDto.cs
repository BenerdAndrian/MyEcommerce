using System.ComponentModel.DataAnnotations;

public class CreateUserDto
{
    [StringLength(100)]
    public string UserName { set; get; }
    [EmailAddress]
    public string Email { set; get; }
    [Required]
    public int RoleID { set; get; }
}