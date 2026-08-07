using System.ComponentModel.DataAnnotations;

public class CreateOptionValueDto
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "ProductOptionID không hợp lệ.")]
    public int ProductOptionID { get; set; }

    [Required(ErrorMessage = "Giá trị option không được để trống.")]
    [StringLength(100, ErrorMessage = "Giá trị option không được vượt quá 100 ký tự.")]
    public string Value { get; set; } = null!;
}