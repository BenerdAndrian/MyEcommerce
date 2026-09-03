using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("UserReports")]
public class UserReport : Entity
{
  

    public int UserId { get; set; }
    public virtual User User { get; set; } = null!;

    public int ReportId { get; set; }
    public Report Report { get; set; } = null!;

    // Thông tin bổ sung / lý do khác
    public string? Data { get; set; }

}