using System.ComponentModel.DataAnnotations;

public class CreateCategoryDto
{
    [Required]
    [StringLength(100)]
    public string CategoryName { get; set; } = string.Empty;

    [StringLength(500)]
    public string CategoryDescription { get; set; } = string.Empty;
}