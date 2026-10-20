using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class UserRepository
    : BaseRepository<User>,
      IUserRepository
{
    public UserRepository(StoreDbContext context)
        : base(context)
    {
    }

    // Rank hiện tại của user = UserRank có ExpiredAt == null.
    // Trả về RankId, 0 nếu user chưa có rank.
    public async Task<int> GetUserRankAsync(int userId)
    {
        return await _storeDbContext.Set<UserRank>()
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.ExpiredAt == null)
            .OrderByDescending(x => x.RecentUpRankAt)
            .Select(x => x.RankId)
            .FirstOrDefaultAsync();
    }

    public async Task<Dictionary<int, int>> GetRankPointsAsync()
    {
        return await _storeDbContext.Set<Rank>().AsNoTracking()
            .ToDictionaryAsync(x => x.Id, x => x.RequiredPoints);
    }

    public async Task<User?> GetByUsernameAsync(string username)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x => x.UserName == username);
    }

    public async Task<User?> GetByEmailAsync(string email)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x => x.Email == email);
    }

    public async Task<bool> ExistsByEmailAsync(
        string email,
        int? excludeUserId = null)
    {
        return await _dbSet.AnyAsync(x =>
            x.Email == email &&
            (!excludeUserId.HasValue ||
             x.Id != excludeUserId.Value));
    }

    // Admin: lọc + phân trang + chiếu thẳng sang DTO trong SQL (trước đọc cả bảng User)
    public async Task<PagedResult<UserResponseDto>> QueryUsersAsync(UserQueryDto request)
    {
        var query = _dbSet.AsNoTracking();

        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
            query = query.Where(x => x.UserName.Contains(search) || x.Email.Contains(search));

        query = (request.Status?.Trim().ToLowerInvariant()) switch
        {
            "locked" => query.Where(x => x.DeletedAt == null && x.LockedAt != null),
            "deleted" => query.Where(x => x.DeletedAt != null),
            "all" => query,
            null or "" or "active" => query.Where(x => x.DeletedAt == null && x.LockedAt == null),
            _ => throw new BadRequestException("Status không hợp lệ (active | locked | deleted | all).")
        };

        var role = request.Role?.Trim();
        if (!string.IsNullOrEmpty(role))
        {
            var userRoles = _storeDbContext.Set<UserRole>();
            var roles = _storeDbContext.Set<Role>();
            query = query.Where(x =>
                x.Role.RoleName == role ||
                userRoles.Any(ur => ur.UserId == x.Id && roles.Any(r => r.Id == ur.RoleId && r.RoleName == role)));
        }

        query = (request.SortBy?.Trim().ToLowerInvariant(), request.Descending) switch
        {
            ("username", true) => query.OrderByDescending(x => x.UserName).ThenBy(x => x.Id),
            ("username", false) => query.OrderBy(x => x.UserName).ThenBy(x => x.Id),
            ("id", false) => query.OrderBy(x => x.Id),
            _ => query.OrderByDescending(x => x.Id)
        };

        var page = await query
            .Select(x => new UserResponseDto
            {
                UserID = x.Id,
                UserName = x.UserName,
                Email = x.Email,
                RoleID = x.RoleID,
                RoleName = x.Role.RoleName,
                AvatarUrl = x.AvatarUrl,
                CreatedAt = x.CreatedAt,
                EmailConfirmedAt = x.EmailConfirmedAt,
                LockedAt = x.LockedAt,
                LockReason = x.LockReason,
                DeletedAt = x.DeletedAt
            })
            .ToPagedResultAsync(request.CurrentPage, request.PageSize);

        // Role hiệu lực của đúng các user trong trang: 1 truy vấn cho cả trang (không N+1)
        var ids = page.Items.Select(x => x.UserID).ToList();
        var extra = await _storeDbContext.Set<UserRole>().AsNoTracking()
            .Where(x => ids.Contains(x.UserId))
            .Join(_storeDbContext.Set<Role>(), ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.RoleName })
            .ToListAsync();

        foreach (var user in page.Items)
        {
            user.Roles = extra.Where(x => x.UserId == user.UserID).Select(x => x.RoleName)
                .Append(user.RoleName)
                .Distinct()
                .OrderBy(x => x)
                .ToList();
        }

        return page;
    }
}
