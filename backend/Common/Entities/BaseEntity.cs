//lớp kế thừa 3 thuộc tính
using System.ComponentModel.DataAnnotations;

public abstract class BaseEntity
{
    [Key]
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}