using ef;
using es;
using Microsoft.EntityFrameworkCore;

// Tích điểm + xếp hạng thành viên (s15e, user duyệt 2026-10-21). Gọi từ handler sự kiện (đơn hoàn tất, hoàn tiền xong)
// và worker (hết kỳ hạng, gán hạng 0 điểm cho khách mới, bù đơn bị sót). Mọi thao tác idempotent: gọi lại không cộng /
// trừ lần 2 (unique index sổ điểm) và chỉ đổi hạng khi LoyaltyRules.Decide nói đổi.
public interface ILoyaltyService
{
    Task AwardForOrderAsync(int orderId, CancellationToken cancellationToken = default);
    Task ApplyRefundAsync(int refundId, CancellationToken cancellationToken = default);
    Task EvaluateAsync(int userId, CancellationToken cancellationToken = default);
    Task<int> ProcessDueAsync(int batchSize = 200, CancellationToken cancellationToken = default);
    Task<LoyaltyStatusDto> GetStatusAsync(int userId, CancellationToken cancellationToken = default);
}

public class LoyaltyStatusDto
{
    public int UserId { get; set; }
    public int? RankId { get; set; }
    public string? RankName { get; set; }
    // Điểm trong cửa sổ của hạng hiện tại (hoặc tổng nếu chưa có hạng)
    public int Points { get; set; }
    public DateTime? ValidUntil { get; set; }
    public int? NextRankId { get; set; }
    public string? NextRankName { get; set; }
    public int? PointsToNextRank { get; set; }
    public int MoneyPerPoint { get; set; }
    public List<LoyaltyEntryDto> RecentEntries { get; set; } = [];
}

public class LoyaltyEntryDto
{
    public LoyaltyEntryKind Kind { get; set; }
    public int OrderId { get; set; }
    public int Points { get; set; }
    public decimal BasisAmount { get; set; }
    public DateTime OccurredAt { get; set; }
}

public class LoyaltyService(
    StoreDbContext db,
    IBusinessSettingsService settings,
    ICurrentUserService currentUser,
    TimeProvider timeProvider,
    ILogger<LoyaltyService> logger) : ILoyaltyService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task AwardForOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<Order>().AsNoTracking().Include(x => x.OrderItems)
            .FirstOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        if (order == null || order.OrderFulfillmentStatus != OrderFulfillmentStatus.Completed)
            return;

        if (!await db.Set<LoyaltyPointEntry>().AnyAsync(x => x.OrderId == orderId && x.Kind == LoyaltyEntryKind.Earn, cancellationToken))
        {
            var rate = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyMoneyPerPoint, cancellationToken);
            var net = await NetProductAmountAsync(order, cancellationToken);
            db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
            {
                UserId = order.UserID,
                Kind = LoyaltyEntryKind.Earn,
                OrderId = order.Id,
                Points = LoyaltyRules.PointsFor(net, rate),
                BasisAmount = net,
                MoneyPerPoint = rate,
                OccurredAt = order.CompletedAt ?? Now,
                CreatedAt = Now
            });

            if (!await TrySaveAsync(cancellationToken))
                return;   // lần xử lý song song khác đã cộng
        }

        await EvaluateAsync(order.UserID, cancellationToken);
    }

    // Hoàn tiền xong sau khi đơn đã được cộng điểm: điểm của đơn = floor(tiền hàng còn lại / tỷ lệ lúc cộng).
    // Hoàn trước khi hoàn tất thì không làm gì (lúc cộng đã trừ phần hoàn).
    public async Task ApplyRefundAsync(int refundId, CancellationToken cancellationToken = default)
    {
        var refund = await db.Set<PaymentRefund>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == refundId, cancellationToken);
        if (refund == null || refund.Status != PaymentRefundStatus.Completed || refund.ProductAmount <= 0)
            return;

        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking().Where(x => x.OrderId == refund.OrderId).ToListAsync(cancellationToken);
        var earn = entries.FirstOrDefault(x => x.Kind == LoyaltyEntryKind.Earn);
        if (earn == null || entries.Any(x => x.PaymentRefundId == refundId))
            return;

        var order = await db.Set<Order>().AsNoTracking().Include(x => x.OrderItems).SingleAsync(x => x.Id == refund.OrderId, cancellationToken);
        var target = LoyaltyRules.PointsFor(await NetProductAmountAsync(order, cancellationToken), earn.MoneyPerPoint);
        var delta = target - entries.Sum(x => x.Points);
        if (delta >= 0)
            return;

        db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
        {
            UserId = order.UserID,
            Kind = LoyaltyEntryKind.RefundDeduct,
            OrderId = order.Id,
            PaymentRefundId = refund.Id,
            Points = delta,
            BasisAmount = refund.ProductAmount,
            MoneyPerPoint = earn.MoneyPerPoint,
            OccurredAt = refund.CompletedAt ?? Now,
            CreatedAt = Now
        });

        if (await TrySaveAsync(cancellationToken))
            await EvaluateAsync(order.UserID, cancellationToken);
    }

    public async Task EvaluateAsync(int userId, CancellationToken cancellationToken = default)
    {
        var now = Now;
        var ranks = await db.Set<Rank>().AsNoTracking().ToListAsync(cancellationToken);
        var active = ranks.Where(x => x.IsActive).Select(Info).ToList();
        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => new LoyaltyRules.Entry(x.Points, x.OccurredAt)).ToListAsync(cancellationToken);

        var current = await db.Set<UserRank>().FirstOrDefaultAsync(x => x.UserId == userId && x.ExpiredAt == null, cancellationToken);
        var currentRank = current == null ? null : ranks.FirstOrDefault(x => x.Id == current.RankId);
        var resolved = LoyaltyRules.Resolve(active, entries, now);
        var change = LoyaltyRules.Decide(currentRank == null ? null : Info(currentRank), currentRank?.IsActive == true,
            current?.ValidUntil, resolved.Rank, now);

        switch (change)
        {
            case LoyaltyRules.Change.None:
                return;
            case LoyaltyRules.Change.Keep:
                if (current!.CurrentPoints == PointsFor(currentRank!, entries, now))
                    return;
                current.CurrentPoints = PointsFor(currentRank!, entries, now);
                break;
            case LoyaltyRules.Change.Renew:
                current!.CurrentPoints = resolved.Points;
                current.ValidUntil = LoyaltyRules.ValidUntil(resolved.Rank!, now);
                break;
            case LoyaltyRules.Change.Drop:
                current!.ExpiredAt = now;
                current.RecentDownRankAt = now;
                break;
            default:   // Assign / Upgrade / Downgrade
                if (current != null)
                    current.ExpiredAt = now;
                db.Set<UserRank>().Add(new UserRank
                {
                    UserId = userId,
                    RankId = resolved.Rank!.RankId,
                    CurrentPoints = resolved.Points,
                    RecentUpRankAt = change == LoyaltyRules.Change.Downgrade ? null : now,
                    RecentDownRankAt = change == LoyaltyRules.Change.Downgrade ? now : null,
                    ValidUntil = LoyaltyRules.ValidUntil(resolved.Rank, now)
                });
                break;
        }

        if (await TrySaveAsync(cancellationToken) && change != LoyaltyRules.Change.Keep)
            logger.LogInformation("Loyalty: user {UserId} {Change} → rank {RankId} ({Points} điểm)", userId, change, resolved.Rank?.RankId, resolved.Points);
    }

    // Worker: bù đơn hoàn tất chưa cộng (sự kiện trước khi có tính năng / bị lỗi), xét hạng hết kỳ, gán hạng 0 điểm
    public async Task<int> ProcessDueAsync(int batchSize = 200, CancellationToken cancellationToken = default)
    {
        var processed = 0;
        var now = Now;

        var missed = await db.Set<Order>().AsNoTracking()
            .Where(x => x.OrderFulfillmentStatus == OrderFulfillmentStatus.Completed &&
                        !db.Set<LoyaltyPointEntry>().Any(e => e.OrderId == x.Id && e.Kind == LoyaltyEntryKind.Earn))
            .OrderBy(x => x.Id).Select(x => x.Id).Take(batchSize).ToListAsync(cancellationToken);
        foreach (var orderId in missed)
        {
            await AwardForOrderAsync(orderId, cancellationToken);
            processed++;
        }

        var expired = await db.Set<UserRank>().AsNoTracking()
            .Where(x => x.ExpiredAt == null && x.ValidUntil != null && x.ValidUntil <= now)
            .Select(x => x.UserId).Take(batchSize).ToListAsync(cancellationToken);

        var hasBaseRank = await db.Set<Rank>().AnyAsync(x => x.IsActive && x.RequiredPoints == 0, cancellationToken);
        var unranked = hasBaseRank
            ? await db.Set<User>().AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Role.RoleName == "Customer" &&
                            !db.Set<UserRank>().Any(r => r.UserId == x.Id && r.ExpiredAt == null))
                .Select(x => x.Id).Take(batchSize).ToListAsync(cancellationToken)
            : [];

        foreach (var userId in expired.Concat(unranked).Distinct())
        {
            await EvaluateAsync(userId, cancellationToken);
            processed++;
        }

        return processed;
    }

    // Riêng tư như lịch sử hạng (s15): chủ tài khoản hoặc Admin
    public async Task<LoyaltyStatusDto> GetStatusAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (userId != currentUser.UserId && !currentUser.IsInRole("Admin"))
            throw new NotFoundException("Không tìm thấy user.");
        if (!await db.Set<User>().AnyAsync(x => x.Id == userId, cancellationToken))
            throw new NotFoundException("Không tìm thấy user.");

        var now = Now;
        var ranks = await db.Set<Rank>().AsNoTracking().Where(x => x.IsActive).ToListAsync(cancellationToken);
        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking().Where(x => x.UserId == userId)
            .OrderByDescending(x => x.OccurredAt).ToListAsync(cancellationToken);
        var points = entries.Select(x => new LoyaltyRules.Entry(x.Points, x.OccurredAt)).ToList();
        var current = await db.Set<UserRank>().AsNoTracking().Include(x => x.Rank)
            .FirstOrDefaultAsync(x => x.UserId == userId && x.ExpiredAt == null, cancellationToken);

        var currentRequired = current?.Rank.RequiredPoints ?? -1;
        var next = ranks.Where(x => x.RequiredPoints > currentRequired).OrderBy(x => x.RequiredPoints).FirstOrDefault();

        return new LoyaltyStatusDto
        {
            UserId = userId,
            RankId = current?.RankId,
            RankName = current?.Rank.RankName,
            Points = current == null ? LoyaltyRules.PointsInWindow(points, null, now) : PointsFor(current.Rank, points, now),
            ValidUntil = current?.ValidUntil,
            NextRankId = next?.Id,
            NextRankName = next?.RankName,
            PointsToNextRank = next == null ? null : Math.Max(0, next.RequiredPoints - LoyaltyRules.PointsInWindow(points, next.ExpirationDays, now)),
            MoneyPerPoint = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyMoneyPerPoint, cancellationToken),
            RecentEntries = entries.Take(50).Select(x => new LoyaltyEntryDto
            {
                Kind = x.Kind,
                OrderId = x.OrderId,
                Points = x.Points,
                BasisAmount = x.BasisAmount,
                OccurredAt = x.OccurredAt
            }).ToList()
        };
    }

    // Tiền hàng khách đã trả (không phí ship) − phần hàng đã hoàn xong (sổ hoàn tiền)
    private async Task<decimal> NetProductAmountAsync(Order order, CancellationToken cancellationToken)
    {
        var paid = order.OrderItems.Sum(OrderItemPricing.PaidProductAmount);
        var refunded = (await db.Set<PaymentRefund>().AsNoTracking()
            .Where(x => x.OrderId == order.Id && x.Status == PaymentRefundStatus.Completed)
            .Select(x => x.ProductAmount).ToListAsync(cancellationToken)).Sum();
        return Math.Max(0m, paid - refunded);
    }

    private static int PointsFor(Rank rank, IReadOnlyCollection<LoyaltyRules.Entry> entries, DateTime now) =>
        LoyaltyRules.PointsInWindow(entries, rank.ExpirationDays, now);

    private static LoyaltyRules.RankInfo Info(Rank rank) => new(rank.Id, rank.RequiredPoints, rank.ExpirationDays);

    // Unique index (sổ điểm / 1 hạng hiện tại) chặn bản trùng khi 2 lần xử lý chạy song song → coi như đã xử lý
    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
