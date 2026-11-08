using System.Data;
using System.Linq.Expressions;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PromotionRepository
    : BaseRepository<Promotion>,
      IPromotionRepository
{
    public PromotionRepository(StoreDbContext context)
        : base(context)
    {
    }
 public async Task<List<Promotion>> GetCandidatePromotions(
    List<PromotionTargetItem> items, SalesChannel channel = SalesChannel.Online, IReadOnlyCollection<int>? ownPromotionIds = null)
{
    var own = ownPromotionIds?.ToList() ?? [];
    var channelFlag = PromotionChannelRules.Flag(channel);
    var productIds = items
        .Select(x => x.ProductId)
        .Distinct()
        .ToList();

    var productVariantIds = items
        .Select(x => x.ProductVariantId)
        .Distinct()
        .ToList();

    var categoryIds = items
        .Select(x => x.CategoryId)
        .Distinct()
        .ToList();

    var tagIds = items
        .SelectMany(x => x.TagIds)
        .Distinct()
        .ToList();

    var now = DateTime.UtcNow;

    // Chỉ promotion tự động đang chạy và còn lượt (tính cả lượt đang giữ chỗ).
    // Trước đây không lọc IsActive/thời gian/lượt và không load Rewards (promotion
    // không bao giờ có reward -> không giảm giá).
    return await _dbSet
        .AsNoTracking()
        .Include(x => x.PromotionRules)
        .Include(x => x.PromotionTargets)
        .Include(x => x.PromotionRewards)
        .Where(promotion =>
            !promotion.IsUserAppliedPromotion
            &&
            (promotion.Channels & channelFlag) != 0
            &&
            promotion.IsActive
            &&
            promotion.StartedAt <= now
            &&
            (promotion.EndedAt == null || promotion.EndedAt >= now)
            &&
            (promotion.UsageLimit == null ||
             promotion.UsageLimit <= 0 ||
             promotion.UsedCount + promotion.Reserve < promotion.UsageLimit ||
             own.Contains(promotion.Id))
            &&
            (
                // Item scope
                promotion.PromotionTargets.Any(target =>
                    (target.TargetType == PromotionTargetType.Product &&
                     target.ProductId.HasValue &&
                     productIds.Contains(target.ProductId.Value))

                    ||

                    (target.TargetType == PromotionTargetType.ProductVariant &&
                     target.ProductVariantId.HasValue &&
                     productVariantIds.Contains(target.ProductVariantId.Value))

                    ||

                    (target.TargetType == PromotionTargetType.Category &&
                     target.CategoryId.HasValue &&
                     categoryIds.Contains(target.CategoryId.Value))

                    ||

                    (target.TargetType == PromotionTargetType.Tag &&
                     target.TagId.HasValue &&
                     tagIds.Contains(target.TagId.Value))
                )

                ||

                // Order scope
                promotion.PromotionRules.Any(rule =>
                    rule.PromotionRuleType ==
                    PromotionRuleType.OrderSubTotal)

                ||

                // User scope
                promotion.PromotionRules.Any(rule =>
                    rule.PromotionRuleType ==
                    PromotionRuleType.UserRank)
            )
        )
        .ToListAsync();
}

  public async Task<List<Promotion>> GetAutoPromotionsByTargetsAsync(
    List<int> productIds,
    List<int> productVariantIds,
    List<int> categoryIds,
    List<int> tagIds)
{
    return await _dbSet
        .AsNoTracking()
        .Include(x => x.PromotionRules)
        .Include(x => x.PromotionTargets)
        .Include(x => x.PromotionRewards)
        .Where(x =>
            !x.IsUserAppliedPromotion &&
            x.PromotionTargets.Any(target =>
                (target.ProductId.HasValue &&
                 productIds.Contains(target.ProductId.Value))
                ||
                (target.ProductVariantId.HasValue &&
                 productVariantIds.Contains(target.ProductVariantId.Value))
                ||
                (target.CategoryId.HasValue &&
                 categoryIds.Contains(target.CategoryId.Value))
                ||
                (target.TagId.HasValue &&
                 tagIds.Contains(target.TagId.Value))
            ))
        .ToListAsync();
}
    public async Task<Promotion?> GetPromotionById(int id)
    {
        return await _dbSet
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.PromotionRules)
            .Include(x => x.PromotionRewards)
                .ThenInclude(x => x.Product)
            .Include(x => x.PromotionTargets).ThenInclude(x => x.Product)
            .Include(x => x.PromotionTargets).ThenInclude(x => x.Category)
            .Include(x => x.PromotionTargets).ThenInclude(x => x.Tag)
            .Include(x => x.PromotionVouchers)
                .ThenInclude(x => x.UserVouchers)
            .Include(x => x.PromotionCoupons)
            .FirstOrDefaultAsync(x =>
                x.Id == id);
    }

    // Bản tracked cho sửa: rule/reward/target được thay hết rồi SaveChanges
    public async Task<Promotion?> GetPromotionForUpdateAsync(int id)
    {
        return await _dbSet
            .AsSplitQuery()
            .Include(x => x.PromotionRules)
            .Include(x => x.PromotionRewards)
            .Include(x => x.PromotionTargets)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<bool> PromotionNameExistsAsync(
        string name,
        int? excludePromotionId = null)
    {
        name = name.Trim();

        return await _dbSet.AnyAsync(x =>
            x.PromotionName == name &&
            (!excludePromotionId.HasValue ||
             x.Id != excludePromotionId.Value));
    }

    public async Task<bool> PromotionCodeExistsAsync(
        string code,
        int? excludePromotionId = null)
    {
        code = code.Trim();

        return await _dbSet.AnyAsync(x =>
            x.PromotionCode == code &&
            (!excludePromotionId.HasValue ||
             x.Id != excludePromotionId.Value));
    }

 public async Task<PagedResult<PromotionResponseDto>>
    GetAllPromotions(QueryPromotionDto dto)
{
    IQueryable<Promotion> query =
        _dbSet.AsNoTracking();

    // FILTER
    query = query.ApplyFilter(
        dto.IsActive.HasValue,
        x => x.IsActive == dto.IsActive);

    query = query.ApplyFilter(
        dto.IsStackable.HasValue,
        x => x.IsStackable == dto.IsStackable!.Value);

    query = query.ApplyFilter(
        dto.IsUserAppliedPromotion.HasValue,
        x => x.IsUserAppliedPromotion ==
             dto.IsUserAppliedPromotion!.Value);

    // SEARCH
    if (!string.IsNullOrWhiteSpace(dto.Search))
    {
        var search = dto.Search.Trim();

        query = query.ApplyFilter(
            true,
            x =>
                x.PromotionCode.Contains(search) ||
                x.PromotionName.Contains(search) ||
                (x.Description != null &&
                 x.Description.Contains(search)));
    }

    // SORT
    var sortBy = dto.SortBy?
        .Trim()
        .ToUpperInvariant();

    query = query.ApplySort(
        dto.Descending,
        sortBy,
        new Dictionary<string, Expression<Func<Promotion, object>>>
        {
            ["CREATEDAT"] = x => x.CreatedAt,
            ["USEDCOUNT"] = x => x.UsedCount,
            ["PROMOTIONNAME"] = x => x.PromotionName,
            ["PROMOTIONCODE"] = x => x.PromotionCode,
            ["PROMOTIONID"] = x => x.Id
        },x=>x.Id);

    // PROJECTION + PAGINATION
    var now = DateTime.UtcNow;
    var usableVoucher = PromotionCodeRules.UsableVoucher(now);
    var usableCoupon = PromotionCodeRules.UsableCoupon(now);
    return await query
        .Select(x => new PromotionResponseDto
        {
            PromotionId = x.Id,
            PromotionCode = x.PromotionCode,
            PromotionName = x.PromotionName,
            Description = x.Description,
            UsedCount = x.UsedCount,
            CreatedAt = x.CreatedAt,
            IsActive = x.IsActive,
            StartedAt = x.StartedAt,
            EndedAt = x.EndedAt,
            Priority = x.Priority,
            IsStackable = x.IsStackable,
            IsUserAppliedPromotion = x.IsUserAppliedPromotion,
            NeedsActiveCode = x.IsUserAppliedPromotion
                && !x.PromotionVouchers.AsQueryable().Any(usableVoucher)
                && !x.PromotionCoupons.AsQueryable().Any(usableCoupon),
            Channels = x.Channels,
            UsageLimit = x.UsageLimit
        })
        .ToPagedResultAsync(
            dto.CurrentPage,
            dto.PageSize);
}
public async Task<List<Promotion>> GetByIdsAsync(List<int> promotionIds)
    {
        return await _dbSet.Where(x=>promotionIds.Contains(x.Id)).ToListAsync();
    }

}
