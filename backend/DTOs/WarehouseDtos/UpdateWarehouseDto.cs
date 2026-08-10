using System.ComponentModel.DataAnnotations;

public class UpdateWarehouseDto
{
    [Required]
    public string WarehouseName { get; set; } = null!;

    [Required]
    public string WarehouseAddress { get; set; } = null!;
}