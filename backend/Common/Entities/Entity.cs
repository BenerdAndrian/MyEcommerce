//lớp kế thừa 1 thuộc tính
using System.ComponentModel.DataAnnotations;

public abstract class Entity
{
    [Key]
    public int Id{set;get;}
}