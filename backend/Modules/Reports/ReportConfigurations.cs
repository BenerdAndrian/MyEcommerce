using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        // Tìm report đang chờ của một đối tượng
        builder.HasIndex(x => new { x.TargetType, x.TargetId, x.ReportStatus });
    }
}

public class UserReportConfiguration : IEntityTypeConfiguration<UserReport>
{
    public void Configure(EntityTypeBuilder<UserReport> builder)
    {
        // Mỗi người báo cáo một report một lần (chặn cả khi hai request song song)
        builder.HasIndex(x => new { x.ReportId, x.UserId }).IsUnique();
    }
}

public class ReportTargetConfiguration : IEntityTypeConfiguration<ReportTarget>
{
    public void Configure(EntityTypeBuilder<ReportTarget> builder)
    {
        // Danh mục cố định, trùng giá trị enum ReportTargetType (lý do mẫu tham chiếu tới đây)
        builder.HasData(
            new ReportTarget { Id = (int)ReportTargetType.Comment, TargetName = "Bình luận" },
            new ReportTarget { Id = (int)ReportTargetType.Product, TargetName = "Sản phẩm" },
            new ReportTarget { Id = (int)ReportTargetType.ChatMessage, TargetName = "Tin nhắn hỗ trợ" });
    }
}

public class ReportReasonTemplateConfiguration : IEntityTypeConfiguration<ReportReasonTemplate>
{
    public void Configure(EntityTypeBuilder<ReportReasonTemplate> builder)
    {
        // s15k: mẫu có sẵn trước khi có cột coi như đang bật
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        // Danh sách cho khách: theo loại đối tượng, đang bật, theo thứ tự
        builder.HasIndex(x => new { x.ReportTargetId, x.IsActive, x.SortOrder });
    }
}
