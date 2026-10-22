public interface IReportReasonTemplateRepository
    : IBaseRepository<ReportReasonTemplate>
{
    // Khách: mẫu đang bật của một loại đối tượng, theo thứ tự
    Task<List<ReportReasonTemplateResponseDto>>
        GetByTargetIdAsync(int targetId);

    // Admin: mọi mẫu (lọc theo loại đối tượng / chỉ đang bật)
    Task<List<ReportReasonTemplateResponseDto>> QueryAsync(int? targetId, bool activeOnly);

    Task<ReportReasonTemplateResponseDto?> GetDtoAsync(int id);

    Task<bool> TitleExistsAsync(int targetId, string title, int? exceptId);

    // Đã có báo cáo chọn mẫu này (không xóa được, chỉ tắt)
    Task<bool> IsUsedAsync(int id);
}
