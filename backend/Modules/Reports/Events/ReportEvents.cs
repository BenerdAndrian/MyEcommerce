// Report mới cho một đối tượng (người báo cáo đầu tiên) / một người báo cáo thêm
public sealed record ReportFiled(int ReportId, ReportTargetType TargetType, int TargetId, int ReporterUserId, bool IsNewReport) : DomainEvent;

public sealed record ReportResolved(int ReportId, ReportTargetType TargetType, int TargetId, bool Accepted, int? AffectedUserId) : DomainEvent;
