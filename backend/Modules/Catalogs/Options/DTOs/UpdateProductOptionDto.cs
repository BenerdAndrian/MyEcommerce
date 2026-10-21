using System.ComponentModel.DataAnnotations;

public class UpdateProductOptionDto
{
    [Required(ErrorMessage = "Tên option không được để trống.")]
    [StringLength(50, ErrorMessage = "Tên option không được vượt quá 50 ký tự.")]
    public string Name { get; set; } = null!;

    // null = giữ thứ tự hiện tại
    public int? SortOrder { get; set; }
}