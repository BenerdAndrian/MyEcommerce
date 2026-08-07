using System.ComponentModel.DataAnnotations;

public class CreateProductOptionDto
{
    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "ProductID không hợp lệ.")]
    public int ProductID { get; set; }

    [Required(ErrorMessage = "Tên option không được để trống.")]
    [StringLength(50, ErrorMessage = "Tên option không được vượt quá 50 ký tự.")]
    public string Name { get; set; } = null!;
}