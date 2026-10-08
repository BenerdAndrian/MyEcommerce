using System.ComponentModel.DataAnnotations;

public abstract class IImageEntity
{
    [Key]
    public int Id { get; set; }
    public string ImageUrl{set;get;}
    public string PublicId { get; set; }
}