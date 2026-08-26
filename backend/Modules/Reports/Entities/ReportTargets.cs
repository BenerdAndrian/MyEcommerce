using System.ComponentModel.DataAnnotations.Schema;

[Table("ReportTargets")]
public class ReportTarget
{
    public int ReportTargetId { get; set; }

    public string TargetName { get; set; } = null!;
}