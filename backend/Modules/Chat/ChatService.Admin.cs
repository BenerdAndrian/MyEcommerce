using es;
using Microsoft.EntityFrameworkCore;

public sealed partial class ChatService
{
    public async Task<List<ChatGrantRowDto>> GrantsAsync(CancellationToken ct = default)
    {
        access.Admin();
        var grants = await db.Set<ChatGrant>().AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var names = await userNames.GetNamesAsync(grants.Select(x => x.UserId), ct);
        return grants.Select(x => new ChatGrantRowDto(x.Id, x.UserId, names.NameOf(x.UserId), x.RoleName, x.StoreId, x.GrantedByUserId, x.CreatedAt)).ToList();
    }

    public async Task<ChatGrant> GrantAsync(ChatGrantDto dto, CancellationToken ct = default)
    {
        access.Admin();
        var role = string.IsNullOrWhiteSpace(dto.RoleName) ? null : dto.RoleName.Trim();
        if ((dto.UserId == null) == (role == null)) throw new BadRequestException("Chọn một người hoặc một vai trò để cấp quyền.");
        if (dto.UserId != null && !await db.Set<User>().AnyAsync(x => x.Id == dto.UserId && x.DeletedAt == null && x.LockedAt == null, ct))
            throw new NotFoundException("Không tìm thấy nhân viên.");
        if (role != null)
        {
            role = await db.Set<Role>().Where(x => x.RoleName == role).Select(x => x.RoleName).SingleOrDefaultAsync(ct)
                ?? throw new NotFoundException("Không tìm thấy vai trò.");
            if (role == "Customer") throw new BadRequestException("Không cấp quyền xem chat cho toàn bộ vai trò Customer; hãy cấp riêng cho nhân viên.");
        }
        if (dto.StoreId != null && !await db.Set<Store>().AnyAsync(x => x.Id == dto.StoreId && x.IsActive, ct))
            throw new NotFoundException("Không tìm thấy cửa hàng.");
        var old = await db.Set<ChatGrant>().SingleOrDefaultAsync(x => x.UserId == dto.UserId && x.RoleName == role && x.StoreId == dto.StoreId, ct);
        if (old != null) return old;
        var grant = new ChatGrant { UserId = dto.UserId, RoleName = role, StoreId = dto.StoreId, QueueKey = dto.StoreId ?? 0, GrantedByUserId = user.UserId, CreatedAt = Now };
        db.Add(grant); await db.SaveChangesAsync(ct); return grant;
    }

    public async Task RevokeAsync(int id, CancellationToken ct = default)
    {
        access.Admin();
        if (await db.Set<ChatGrant>().Where(x => x.Id == id).ExecuteDeleteAsync(ct) == 0)
            throw new NotFoundException("Không tìm thấy quyền chat.");
    }

    public async Task<ChatScheduleDto> ScheduleAsync(CancellationToken ct = default)
    {
        access.Admin();
        var s = await db.Set<ChatSchedule>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct) ?? new();
        return new() { UtcOffsetMinutes = s.UtcOffsetMinutes, OpenMinute = s.OpenMinute, CloseMinute = s.CloseMinute,
            DaysMask = s.DaysMask, AutoReply = s.AutoReply };
    }

    public async Task SetScheduleAsync(ChatScheduleDto dto, CancellationToken ct = default)
    {
        access.Admin();
        if (dto.UtcOffsetMinutes is < -840 or > 840 || dto.OpenMinute is < 0 or > 1439 || dto.CloseMinute is < 1 or > 1440 ||
            dto.OpenMinute == dto.CloseMinute || dto.DaysMask is < 0 or > 127 || string.IsNullOrWhiteSpace(dto.AutoReply) || dto.AutoReply.Trim().Length > 500)
            throw new BadRequestException("Giờ hỗ trợ hoặc mẫu trả lời không hợp lệ.");
        var s = await db.Set<ChatSchedule>().SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (s == null) { s = new() { Id = 1 }; db.Add(s); }
        s.UtcOffsetMinutes = dto.UtcOffsetMinutes; s.OpenMinute = dto.OpenMinute; s.CloseMinute = dto.CloseMinute;
        s.DaysMask = dto.DaysMask; s.AutoReply = dto.AutoReply.Trim(); s.UpdatedAt = Now; s.UpdatedByUserId = user.UserId;
        await db.SaveChangesAsync(ct);
    }

    public async Task<object> MetricsAsync(DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        access.Admin();
        var start = from ?? Now.AddDays(-30); var end = to ?? Now;
        if (end < start || end - start > TimeSpan.FromDays(366)) throw new BadRequestException("Khoảng báo cáo tối đa 366 ngày.");
        var closed = await db.Set<ChatResolution>().Where(x => x.ClosedAt >= start && x.ClosedAt <= end)
            .GroupBy(x => x.StaffUserId).Select(g => new
            {
                staffUserId = g.Key,
                // Tên đăng nhập để bảng số liệu đọc được (trước chỉ hiện "#id")
                staffUserName = db.Set<es.User>().Where(u => u.Id == g.Key).Select(u => u.UserName).FirstOrDefault(),
                closedCount = g.Count(),
                averageFirstResponseSeconds = g.Average(x => (double?)x.FirstResponseSeconds),
                averageResolutionSeconds = g.Average(x => (double)x.ResolutionSeconds)
            }).ToListAsync(ct);
        var assigned = await db.Set<ChatConversation>().Where(x => x.CustomerUserId != null && x.Status != ChatStatus.Closed)
            .GroupBy(x => x.AssignedUserId).Select(g => new { staffUserId = g.Key, count = g.Count() }).ToListAsync(ct);
        return new { from = start, to = end, closed, active = assigned };
    }
}
