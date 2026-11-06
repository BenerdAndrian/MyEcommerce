using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Voucher khách tự lưu (user 2026-11-06): Admin không phải gán từng người. Voucher bật "khách tự lưu" + số lượt lưu tối đa
// (vd. 1000) hiện ở trang ưu đãi; khách đăng nhập bấm "Lưu" → voucher vào ví (UserVoucher), mỗi người một lần, hết lượt thì thôi.
// Dùng ở checkout như voucher được cấp (ví voucher). ⚙️ Không lưu vượt số lượng khi nhiều người bấm cùng lúc: tăng
// ClaimedCount bằng UPDATE có điều kiện (ClaimedCount < ClaimLimit) trong cùng transaction với dòng ví; unique index
// (PromotionVoucherId, UserId) chặn một người lưu hai lần (bấm đúp / hai tab).
public class ClaimableVoucherDto
{
    public int VoucherId { get; set; }
    public string VoucherName { get; set; } = "";
    public string? Description { get; set; }
    public string? PromotionName { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    // Hạn tính từ lúc lưu (voucher không có ngày kết thúc)
    public TimeSpan? ValidTimeDays { get; set; }
    // null = không giới hạn lượt lưu
    public int? Remaining { get; set; }
    public bool IsClaimed { get; set; }
}

public static class VoucherClaimRules
{
    // Lý do không lưu được (null = lưu được). Hết lượt kiểm thêm lần nữa bằng UPDATE có điều kiện lúc lưu.
    public static string? Blocker(PromotionVoucher voucher, DateTime now, bool alreadyClaimed)
    {
        if (!voucher.IsClaimable || !voucher.IsActive)
            return "Voucher này không mở cho khách tự lưu.";
        if (now < voucher.StartedAt)
            return "Voucher chưa tới thời gian lưu.";
        if (voucher.EndedAt.HasValue && now >= voucher.EndedAt.Value)
            return "Voucher đã hết hạn.";
        if (alreadyClaimed)
            return "Bạn đã lưu voucher này.";
        if (Remaining(voucher) == 0)
            return "Voucher đã hết lượt lưu.";
        return null;
    }

    // Lượt lưu còn lại; null = không giới hạn (ClaimLimit 0)
    public static int? Remaining(PromotionVoucher voucher) =>
        voucher.ClaimLimit > 0 ? Math.Max(0, voucher.ClaimLimit - voucher.ClaimedCount) : null;

    // Một chỗ dựng dòng ví voucher (Admin cấp + khách tự lưu): hạn = ngày kết thúc của voucher, không có thì N ngày từ lúc nhận
    public static UserVoucher Issue(PromotionVoucher voucher, int userId, DateTime now) => new()
    {
        PromotionVoucherId = voucher.Id,
        UserId = userId,
        IssuedAt = now,
        ExpiredAt = voucher.EndedAt ?? (voucher.ValidTimeDays.HasValue ? now.Add(voucher.ValidTimeDays.Value) : null),
        ValidationTimeDays = voucher.ValidTimeDays,
        IsUsed = false
    };
}

public interface IVoucherClaimService
{
    Task<List<ClaimableVoucherDto>> ListAsync(CancellationToken ct = default);
    Task<ClaimableVoucherDto> ClaimAsync(int voucherId, CancellationToken ct = default);
}

public sealed class VoucherClaimService(StoreDbContext db, IUnitOfWork unitOfWork, ICurrentUserService currentUser) : IVoucherClaimService
{
    // Voucher đang mở cho khách lưu (đang bật, trong thời gian, còn lượt hoặc khách này đã lưu); khách đăng nhập thấy cờ đã lưu
    public async Task<List<ClaimableVoucherDto>> ListAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        int? userId = currentUser.Roles.Count > 0 ? currentUser.UserId : null;
        var vouchers = await db.Set<PromotionVoucher>().AsNoTracking()
            .Include(x => x.Promotion)
            .Where(x => x.IsClaimable && x.IsActive && x.StartedAt <= now && (x.EndedAt == null || x.EndedAt > now))
            .OrderBy(x => x.EndedAt == null).ThenBy(x => x.EndedAt).ThenBy(x => x.Id)
            .ToListAsync(ct);
        var claimed = userId is int id
            ? (await db.Set<UserVoucher>().AsNoTracking()
                .Where(x => x.UserId == id && vouchers.Select(v => v.Id).Contains(x.PromotionVoucherId))
                .Select(x => x.PromotionVoucherId).ToListAsync(ct)).ToHashSet()
            : [];
        return vouchers
            .Where(x => claimed.Contains(x.Id) || VoucherClaimRules.Remaining(x) != 0)
            .Select(x => ToDto(x, claimed.Contains(x.Id)))
            .ToList();
    }

    public async Task<ClaimableVoucherDto> ClaimAsync(int voucherId, CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        var now = DateTime.UtcNow;
        var voucher = await db.Set<PromotionVoucher>().Include(x => x.Promotion).SingleOrDefaultAsync(x => x.Id == voucherId, ct)
                      ?? throw new NotFoundException("Không tìm thấy voucher.");
        var already = await db.Set<UserVoucher>().AnyAsync(x => x.UserId == userId && x.PromotionVoucherId == voucherId, ct);
        if (VoucherClaimRules.Blocker(voucher, now, already) is { } reason)
            throw new BadRequestException(reason);

        await unitOfWork.BeginTransactionAsync();
        try
        {
            // Giữ một lượt: chỉ tăng khi còn lượt (hai khách tranh lượt cuối → một người được)
            var taken = await db.Set<PromotionVoucher>()
                .Where(x => x.Id == voucherId && x.IsClaimable && (x.ClaimLimit == 0 || x.ClaimedCount < x.ClaimLimit))
                .ExecuteUpdateAsync(x => x.SetProperty(v => v.ClaimedCount, v => v.ClaimedCount + 1), ct);
            if (taken == 0)
                throw new BadRequestException("Voucher đã hết lượt lưu.");

            db.Add(VoucherClaimRules.Issue(voucher, userId, now));
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync();
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync();
            throw new BadRequestException("Bạn đã lưu voucher này.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync();
            throw;
        }

        voucher.ClaimedCount++;
        return ToDto(voucher, true);
    }

    private static ClaimableVoucherDto ToDto(PromotionVoucher x, bool claimed) => new()
    {
        VoucherId = x.Id,
        VoucherName = x.VoucherName,
        Description = string.IsNullOrWhiteSpace(x.Description) ? null : x.Description,
        PromotionName = x.Promotion?.PromotionName,
        StartedAt = x.StartedAt,
        EndedAt = x.EndedAt,
        ValidTimeDays = x.ValidTimeDays,
        Remaining = VoucherClaimRules.Remaining(x),
        IsClaimed = claimed
    };
}

[ApiController]
public class VoucherClaimController(IVoucherClaimService claims) : ControllerBase
{
    // GET api/vouchers/claimable — công khai: voucher khách tự lưu được (đăng nhập: kèm cờ đã lưu)
    [AllowAnonymous]
    [HttpGet("api/vouchers/claimable")]
    public async Task<ActionResult<List<ClaimableVoucherDto>>> List(CancellationToken ct) => Ok(await claims.ListAsync(ct));

    // POST api/vouchers/{id}/claim — khách lưu voucher vào ví (mỗi người một lần)
    [Authorize(Roles = "Customer")]
    [HttpPost("api/vouchers/{id:int}/claim")]
    public async Task<ActionResult<ClaimableVoucherDto>> Claim(int id, CancellationToken ct) => Ok(await claims.ClaimAsync(id, ct));
}

public sealed class UserVoucherClaimConfiguration : Microsoft.EntityFrameworkCore.IEntityTypeConfiguration<UserVoucher>
{
    // Một khách giữ một voucher một lần (Admin cấp hay tự lưu)
    public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<UserVoucher> builder) =>
        builder.HasIndex(x => new { x.PromotionVoucherId, x.UserId }).IsUnique();
}
