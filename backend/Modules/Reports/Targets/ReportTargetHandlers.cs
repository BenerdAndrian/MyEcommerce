using ef;
using Microsoft.EntityFrameworkCore;

// Một loại đối tượng có thể bị báo cáo = một handler (tự đăng ký): đối tượng có tồn tại không, ai được báo cáo,
// chấp nhận thì làm gì. Thêm loại mới (vd. đánh giá) không sửa ReportService.
public interface IReportTargetHandler
{
    ReportTargetType Type { get; }

    // Ném NotFound/BadRequest nếu không được báo cáo đối tượng này
    Task EnsureReportableAsync(int targetId, ICurrentUserService reporter, CancellationToken cancellationToken);

    // Hành động khi Admin chấp nhận (thay đổi được lưu cùng report)
    Task OnAcceptedAsync(int targetId, CancellationToken cancellationToken);

    // Người bị ảnh hưởng khi report được chấp nhận (để thông báo), null nếu không có
    Task<int?> AffectedUserIdAsync(int targetId, CancellationToken cancellationToken);
}

public sealed class CommentReportTargetHandler(StoreDbContext db) : IReportTargetHandler
{
    public ReportTargetType Type => ReportTargetType.Comment;

    public async Task EnsureReportableAsync(int targetId, ICurrentUserService reporter, CancellationToken cancellationToken)
    {
        // Khách và shop (Admin) báo cáo được comment, trừ comment của chính mình; comment đã ẩn thì không cần
        var comment = await db.Set<es.Comment>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == targetId && x.IsActive, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy bình luận.");

        if (comment.UserId == reporter.UserId)
            throw new BadRequestException("Không thể báo cáo bình luận của chính bạn.");
    }

    public async Task OnAcceptedAsync(int targetId, CancellationToken cancellationToken)
    {
        // Quyết định user s13: chấp nhận report bình luận → tự ẩn (Admin hiện lại được)
        var comment = await db.Set<es.Comment>().FirstOrDefaultAsync(x => x.Id == targetId, cancellationToken);
        if (comment != null)
            comment.IsActive = false;
    }

    public async Task<int?> AffectedUserIdAsync(int targetId, CancellationToken cancellationToken) =>
        await db.Set<es.Comment>().Where(x => x.Id == targetId).Select(x => (int?)x.UserId).FirstOrDefaultAsync(cancellationToken);
}

public sealed class ProductReportTargetHandler(StoreDbContext db) : IReportTargetHandler
{
    public ReportTargetType Type => ReportTargetType.Product;

    public async Task EnsureReportableAsync(int targetId, ICurrentUserService reporter, CancellationToken cancellationToken)
    {
        // Sản phẩm của shop: khách báo cáo (Admin là shop, không tự báo cáo sản phẩm của mình)
        if (!reporter.IsInRole("Customer"))
            throw new ForbiddenException("Chỉ khách hàng báo cáo được sản phẩm.");

        if (!await db.Set<Product>().AnyAsync(x => x.Id == targetId, cancellationToken))
            throw new NotFoundException("Không tìm thấy sản phẩm.");
    }

    // Ghi nhận để Admin xử lý tiếp (sửa mô tả, ngừng bán...) — không tự động thay đổi sản phẩm
    public Task OnAcceptedAsync(int targetId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int?> AffectedUserIdAsync(int targetId, CancellationToken cancellationToken) => Task.FromResult<int?>(null);
}

public static class ReportTargetServiceRegistration
{
    public static IServiceCollection AddReportTargetHandlers(this IServiceCollection services)
    {
        foreach (var handler in typeof(IReportTargetHandler).Assembly.GetTypes()
                     .Where(t => !t.IsAbstract && !t.IsInterface && typeof(IReportTargetHandler).IsAssignableFrom(t)))
            services.AddScoped(typeof(IReportTargetHandler), handler);
        return services;
    }
}
