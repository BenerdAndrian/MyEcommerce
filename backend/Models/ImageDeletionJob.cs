using System.ComponentModel.DataAnnotations.Schema;

[Table("ImageDeletionJobs")]
public class ImageDeletionJob : Entity
{
    public string PublicId { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public int RetryCount { get; set; }


}