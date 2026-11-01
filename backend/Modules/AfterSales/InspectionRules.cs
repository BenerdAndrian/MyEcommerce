// Câu khách đọc khi hàng trả không đạt kiểm định (ResolutionNote): nhãn lý do + ghi chú của kho
public static class InspectionRules
{
    public static string RejectedNote(InspectionReason reason, string? note) =>
        string.IsNullOrWhiteSpace(note)
            ? $"Không đạt kiểm định: {ReasonCatalog.InspectionLabel(reason)}."
            : $"Không đạt kiểm định: {ReasonCatalog.InspectionLabel(reason)}. {note.Trim()}";
}
