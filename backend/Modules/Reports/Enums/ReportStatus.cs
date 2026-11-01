// Giá trị đã lưu: chỉ thêm vào cuối. Luồng hiện tại: Pending → Accepted | Rejected (Confirmed/Processing/Completed cũ).
public enum ReportStatus
{
    Pending,
    Confirmed,
    Processing,
    Completed,
    Accepted,
    Rejected
}

// Trùng Id với bảng ReportTargets (seed) để lý do mẫu (ReportReasonTemplates.ReportTargetId) dùng chung
public enum ReportTargetType
{
    Comment = 1,
    Product = 2,
    ChatMessage = 3
}
