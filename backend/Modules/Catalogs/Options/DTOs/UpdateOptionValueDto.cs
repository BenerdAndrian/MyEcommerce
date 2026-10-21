using System.ComponentModel.DataAnnotations;

public class UpdateOptionValueDto
{
    [Required(ErrorMessage = "Giá trị option không được để trống.")]
    [StringLength(100, ErrorMessage = "Giá trị option không được vượt quá 100 ký tự.")]
    public string Value { get; set; } = null!;

    // null = giữ thứ tự hiện tại
    public int? SortOrder { get; set; }
}