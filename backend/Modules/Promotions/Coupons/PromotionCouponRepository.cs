using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PromotionCouponRepository : BaseRepository<PromotionCoupon>, IPromotionCouponRepository
{
    public PromotionCouponRepository(StoreDbContext _context):base(_context){}

    public Task<bool> CodeExistsAsync(string normalizedCode, int? exceptId) =>
        _dbSet.AnyAsync(x => x.Code == normalizedCode && (exceptId == null || x.Id != exceptId));

    public async Task<List<PromotionCoupon>> GetByCouponIdsAsync(List<int> couponIds)
    {
        if (couponIds.Count == 0)
            return [];

        return await _dbSet
            .AsNoTracking()
            .Where(x => couponIds.Contains(x.Id))
            .Include(x => x.Promotion).ThenInclude(p => p.PromotionRules)
            .Include(x => x.Promotion).ThenInclude(p => p.PromotionRewards)
            .Include(x => x.Promotion).ThenInclude(p => p.PromotionTargets)
            .AsSplitQuery()
            .ToListAsync();
    }

    public async Task<bool> HasUserUsedCouponAsync(int couponId, int userId)
    {
        // Lượt đã được trả lại (order hủy / trả hết hàng) thì user được dùng lại coupon
        return await _storeDbContext.Set<OrderPromotion>()
            .AnyAsync(x =>
                x.PromotionCouponId == couponId &&
                x.Order.UserID == userId &&
                x.Order.OrderFulfillmentStatus != OrderFulfillmentStatus.Cancelled &&
                !_storeDbContext.Set<PromotionUsageReservation>().Any(r =>
                    r.OrderId == x.OrderId &&
                    r.PromotionCouponId == couponId &&
                    r.Status == PromotionUsageStatus.Released));
    }

    public async Task<List<PromotionCoupon>> GetCouponsByPromotionId(int promotionId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.PromotionId == promotionId)
            .ToListAsync();
    }

    public async Task<List<PromotionCoupon>> QueryCoupons(QueryCouponDto dto)
    {
        IQueryable<PromotionCoupon> query = _dbSet.AsNoTracking();

        // FILTER
        query = query.ApplyFilter(dto.IsActive.HasValue, x => x.IsActive == dto.IsActive);
        query = query.ApplyFilter(dto.FromDate.HasValue, x => x.StartedAt >= dto.FromDate);
        query = query.ApplyFilter(dto.ToDate.HasValue, x => x.EndedAt <= dto.ToDate);

        // SEARCH
        var search = dto.Search?.Trim() ?? string.Empty;
        query = query.ApplyFilter(
            search.Length > 0,
            x => x.Code.Contains(search) ||
                 (x.Description != null && x.Description.Contains(search)));

        // SORT
        query = query.ApplySort(
            dto.Descending,
            dto.SortBy?.Trim().ToUpperInvariant(),
            new Dictionary<string, System.Linq.Expressions.Expression<Func<PromotionCoupon, object>>>
            {
                ["USAGELIMIT"] = x => x.UsageLimit!,
                ["USEDCOUNT"] = x => x.UsedCount,
                ["STARTEDAT"] = x => x.StartedAt,
                ["ENDEDAT"] = x => x.EndedAt!
            },
            x => x.Id);

        // PAGINATION
        return await query
            .Skip((dto.CurrentPage - 1) * dto.PageSize)
            .Take(dto.PageSize)
            .ToListAsync();
    }
}
