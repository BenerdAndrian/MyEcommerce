using System.ComponentModel.DataAnnotations.Schema;

[Table("ReportTargets")]
public class ReportTarget : Entity
{

    public string TargetName { get; set; } = null!;
}