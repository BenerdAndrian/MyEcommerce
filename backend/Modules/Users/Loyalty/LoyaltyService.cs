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
    // T5 (POS): thu ngân chỉ thấy hạng + điểm dùng được của khách vừa tra SĐT; caller (quầy) tự kiểm quyền nhân viên
    Task<LoyaltyCounterSummary> GetCounterSummaryAsync(int userId, CancellationToken cancellationToken = default);
    Task<LoyaltyStatusDto> AdjustAsync(int userId, LoyaltyAdjustmentRequest request, CancellationToken cancellationToken = default);

    // s15q (loyalty-extras A): cài đặt dùng điểm hiện tại + số điểm khách dùng được
    Task<LoyaltyRedeemOptions> GetRedeemOptionsAsync(int userId, CancellationToken cancellationToken = default);
    // Trừ điểm cho đơn trong transaction đặt hàng (caller SaveChanges); thiếu điểm → 400
    Task RedeemForOrderAsync(int userId, int orderId, int points, decimal discountAmount, CancellationToken cancellationToken = default);
    // Đơn bị hủy / hết hạn thanh toán → trả lại điểm đã dùng (idempotent); đã trả từng phần thì trả phần còn lại
    Task ReturnRedeemedAsync(int orderId, CancellationToken cancellationToken = default);
    // s15v hủy một dòng tại quầy: trả lại `points` điểm đã dùng cho đơn (không vượt phần chưa trả), idempotent theo key. Caller SaveChanges.
    Task<int> ReturnRedeemedPartAsync(int orderId, int points, string key, CancellationToken cancellationToken = default);
}

public sealed record LoyaltyRedeemOptions(bool Enabled, int SpendablePoints, LoyaltyRedeemRules.Terms Terms);

// s15q (loyalty-extras B): Admin cộng (+) / trừ (−) điểm, lý do bắt buộc (mẫu và/hoặc tự nhập)
public class LoyaltyAdjustmentRequest
{
    public int Points { get; set; }
    // false = chỉ điểm tiêu được (quà tặng / bồi thường), không tính lên hạng
    public bool CountsForRank { get; set; } = true;
    public int? ReasonTemplateId { get; set; }
    public string? Reason { get; set; }
}

public sealed record LoyaltyCounterSummary(string? RankName, int SpendablePoints);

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
    // s15q: điểm dùng được để giảm giá (lô chưa hết hạn), tách khỏi điểm hạng
    public int SpendablePoints { get; set; }
    public List<LoyaltyEntryDto> RecentEntries { get; set; } = [];
}

public class LoyaltyEntryDto
{
    public LoyaltyEntryKind Kind { get; set; }
    public int? OrderId { get; set; }
    public int Points { get; set; }
    public decimal BasisAmount { get; set; }
    public DateTime OccurredAt { get; set; }
    public bool CountsForRank { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? Note { get; set; }
}

public class LoyaltyService(
    StoreDbContext db,
    IBusinessSettingsService settings,
    ICurrentUserService currentUser,
    IDomainEventOutbox outbox,
    IReasonTemplateService reasons,
    TimeProvider timeProvider,
    ILogger<LoyaltyService> logger) : ILoyaltyService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task AwardForOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<Order>().AsNoTracking().Include(x => x.OrderItems).ThenInclude(x => x.AddOns)
            .FirstOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        // Khách vãng lai (POS, UserID null) không có tài khoản để tích điểm
        if (order?.UserID is not int userId || order.OrderFulfillmentStatus != OrderFulfillmentStatus.Completed)
            return;

        if (!await db.Set<LoyaltyPointEntry>().AnyAsync(x => x.OrderId == orderId && x.Kind == LoyaltyEntryKind.Earn, cancellationToken))
        {
            var rate = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyMoneyPerPoint, cancellationToken);
            var lifetime = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyPointLifetimeMonths, cancellationToken);
            var net = await NetProductAmountAsync(order, cancellationToken);
            var occurredAt = order.CompletedAt ?? Now;
            db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
            {
                UserId = userId,
                Kind = LoyaltyEntryKind.Earn,
                OrderId = order.Id,
                Points = LoyaltyRules.PointsFor(net, rate),
                BasisAmount = net,
                MoneyPerPoint = rate,
                OccurredAt = occurredAt,
                CreatedAt = Now,
                // Lô điểm tiêu được: hạn dùng snapshot cài đặt lúc cộng (admin đổi sau chỉ áp cho điểm mới)
                ExpiresAt = LoyaltyWalletRules.ExpiresAt(occurredAt, lifetime)
            });

            if (!await TrySaveAsync(cancellationToken))
                return;   // lần xử lý song song khác đã cộng
        }

        await EvaluateAsync(userId, cancellationToken);
    }

    // Hoàn tiền xong sau khi đơn đã được cộng điểm: điểm của đơn = floor(tiền hàng còn lại / tỷ lệ lúc cộng).
    // Hoàn trước khi hoàn tất thì không làm gì (lúc cộng đã trừ phần hoàn).
    public async Task ApplyRefundAsync(int refundId, CancellationToken cancellationToken = default)
    {
        var refund = await db.Set<PaymentRefund>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == refundId, cancellationToken);
        if (refund == null || refund.Status != PaymentRefundStatus.Completed || refund.ProductAmount <= 0)
            return;

        // Chỉ dòng tích / trừ theo đơn (dùng điểm cho đơn này không tính vào phép trừ)
        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking()
            .Where(x => x.OrderId == refund.OrderId && (x.Kind == LoyaltyEntryKind.Earn || x.Kind == LoyaltyEntryKind.RefundDeduct))
            .ToListAsync(cancellationToken);
        var earn = entries.FirstOrDefault(x => x.Kind == LoyaltyEntryKind.Earn);
        if (earn == null || entries.Any(x => x.PaymentRefundId == refundId))
            return;

        var order = await db.Set<Order>().AsNoTracking().Include(x => x.OrderItems).ThenInclude(x => x.AddOns).SingleAsync(x => x.Id == refund.OrderId, cancellationToken);
        // Có dòng Earn thì đơn có khách; vẫn kiểm cho chắc (đơn vãng lai không tích điểm)
        if (order.UserID is not int userId)
            return;
        var target = LoyaltyRules.PointsFor(await NetProductAmountAsync(order, cancellationToken), earn.MoneyPerPoint);
        var delta = target - entries.Sum(x => x.Points);
        if (delta >= 0)
            return;

        db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
        {
            UserId = userId,
            Kind = LoyaltyEntryKind.RefundDeduct,
            OrderId = order.Id,
            PaymentRefundId = refund.Id,
            Points = delta,
            BasisAmount = refund.ProductAmount,
            MoneyPerPoint = earn.MoneyPerPoint,
            OccurredAt = refund.CompletedAt ?? Now,
            CreatedAt = Now
        });

        // Điểm tiêu được cũng giảm tương ứng, nhưng chỉ tới 0 (khách đã tiêu thì không ghi nợ)
        await TouchAccountAsync(userId, cancellationToken);
        var lots = await LoadLotsAsync(userId, cancellationToken);
        ApplyTakes(lots, LoyaltyWalletRules.TakeUpTo(lots.Select(ToLot), -delta, Now));

        if (await TrySaveAsync(cancellationToken))
            await EvaluateAsync(userId, cancellationToken);
    }

    public async Task EvaluateAsync(int userId, CancellationToken cancellationToken = default)
    {
        var now = Now;
        var ranks = await db.Set<Rank>().AsNoTracking().ToListAsync(cancellationToken);
        var active = ranks.Where(x => x.IsActive).Select(Info).ToList();
        var entries = await RankEntriesAsync(userId, cancellationToken);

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
                current.ExpiryReminderSentAt = null;   // kỳ mới: nhắc lại được
                break;
            case LoyaltyRules.Change.Drop:
                current!.ExpiredAt = now;
                current.RecentDownRankAt = now;
                outbox.Add(new MembershipRankChanged(userId, MembershipRankChange.Dropped, currentRank?.RankName, null, null));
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
                // Gán hạng 0 điểm cho khách mới không báo (mọi khách đều có); lên hạng / có hạng có điều kiện / xuống hạng thì báo
                var newRank = ranks.First(x => x.Id == resolved.Rank.RankId);
                if (change != LoyaltyRules.Change.Assign || newRank.RequiredPoints > 0)
                {
                    outbox.Add(new MembershipRankChanged(userId,
                        change == LoyaltyRules.Change.Downgrade ? MembershipRankChange.Downgraded : MembershipRankChange.Upgraded,
                        currentRank?.RankName, newRank.RankName, LoyaltyRules.ValidUntil(resolved.Rank, now)));
                }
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

        processed += await RemindExpiringRanksAsync(now, batchSize, cancellationToken);
        processed += await RemindExpiringPointsAsync(now, batchSize, cancellationToken);
        processed += await ExpirePointsAsync(now, batchSize, cancellationToken);
        return processed;
    }

    // s15q: hạng sắp hết kỳ (trong Loyalty.RankExpiryReminderDays ngày) mà với điểm hiện có khách sẽ xuống / mất hạng →
    // nhắc 1 lần mỗi kỳ (UserRank.ExpiryReminderSentAt, lưu cùng sự kiện trong 1 SaveChanges). 0 ngày = tắt.
    private async Task<int> RemindExpiringRanksAsync(DateTime now, int batchSize, CancellationToken cancellationToken)
    {
        var days = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyRankExpiryReminderDays, cancellationToken);
        if (days <= 0)
            return 0;

        var horizon = now.AddDays(days);
        var due = await db.Set<UserRank>()
            .Where(x => x.ExpiredAt == null && x.ExpiryReminderSentAt == null &&
                        x.ValidUntil != null && x.ValidUntil > now && x.ValidUntil <= horizon)
            .OrderBy(x => x.ValidUntil).Take(batchSize).ToListAsync(cancellationToken);
        if (due.Count == 0)
            return 0;

        var ranks = await db.Set<Rank>().AsNoTracking().ToListAsync(cancellationToken);
        var active = ranks.Where(x => x.IsActive).Select(Info).ToList();
        var reminded = 0;

        foreach (var userRank in due)
        {
            var rank = ranks.FirstOrDefault(x => x.Id == userRank.RankId);
            if (rank == null)
                continue;

            var entries = await RankEntriesAsync(userRank.UserId, cancellationToken);
            var outlook = LoyaltyRules.OutlookAtPeriodEnd(Info(rank), active, entries, userRank.ValidUntil!.Value);

            userRank.ExpiryReminderSentAt = now;   // đã xét kỳ này (giữ được hạng thì cũng không xét lại)
            if (outlook != null)
            {
                outbox.Add(new MembershipRankExpiring(userRank.UserId, rank.RankName, userRank.ValidUntil.Value,
                    outlook.NewRank == null ? null : ranks.First(x => x.Id == outlook.NewRank.RankId).RankName,
                    outlook.PointsMissing));
                reminded++;
            }
        }

        await TrySaveAsync(cancellationToken);
        return reminded;
    }

    // Riêng tư như lịch sử hạng (s15): chủ tài khoản hoặc Admin
    public async Task<LoyaltyStatusDto> GetStatusAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (userId != currentUser.UserId && !currentUser.IsInRole("Admin"))
            throw new NotFoundException("Không tìm thấy user.");
        return await BuildStatusAsync(userId, cancellationToken);
    }

    public async Task<LoyaltyCounterSummary> GetCounterSummaryAsync(int userId, CancellationToken cancellationToken = default)
    {
        var status = await BuildStatusAsync(userId, cancellationToken);
        return new LoyaltyCounterSummary(status.RankName, status.SpendablePoints);
    }

    // Một chỗ tính trạng thái hạng / điểm (chủ tài khoản, Admin, quầy)
    private async Task<LoyaltyStatusDto> BuildStatusAsync(int userId, CancellationToken cancellationToken)
    {
        if (!await db.Set<User>().AnyAsync(x => x.Id == userId, cancellationToken))
            throw new NotFoundException("Không tìm thấy user.");

        var now = Now;
        var ranks = await db.Set<Rank>().AsNoTracking().Where(x => x.IsActive).ToListAsync(cancellationToken);
        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking().Where(x => x.UserId == userId)
            .OrderByDescending(x => x.OccurredAt).ToListAsync(cancellationToken);
        var points = entries.Where(x => x.CountsForRank).Select(x => new LoyaltyRules.Entry(x.Points, x.OccurredAt)).ToList();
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
            SpendablePoints = LoyaltyWalletRules.Balance(entries.Where(x => x.Points > 0).Select(ToLot), now),
            RecentEntries = entries.Take(50).Select(x => new LoyaltyEntryDto
            {
                Kind = x.Kind,
                OrderId = x.OrderId,
                Points = x.Points,
                BasisAmount = x.BasisAmount,
                OccurredAt = x.OccurredAt,
                CountsForRank = x.CountsForRank,
                ExpiresAt = x.ExpiresAt,
                Note = x.Note
            }).ToList()
        };
    }

    // s15q (loyalty-extras B): Admin điều chỉnh điểm. Cộng → lô mới (hạn theo cài đặt hiện tại); trừ → lấy từ các lô sắp
    // hết hạn trước, không cho xuống dưới 0 điểm tiêu được. CountsForRank: có tính lên hạng không (mặc định có).
    // ⚙️ LoyaltyAccount.Version: hai lần trừ cùng lúc không tiêu trùng (bên sau 409).
    public async Task<LoyaltyStatusDto> AdjustAsync(int userId, LoyaltyAdjustmentRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Points == 0)
            throw new BadRequestException("Số điểm điều chỉnh phải khác 0.");
        if (Math.Abs(request.Points) > 10_000_000)
            throw new BadRequestException("Số điểm điều chỉnh quá lớn.");
        if (!await db.Set<User>().AnyAsync(x => x.Id == userId && x.DeletedAt == null, cancellationToken))
            throw new NotFoundException("Không tìm thấy user.");

        var reason = (await reasons.ResolveAsync(ReasonPurpose.LoyaltyAdjust, new ReasonInput(request.ReasonTemplateId, request.Reason)))!;
        var now = Now;

        await TouchAccountAsync(userId, cancellationToken);
        var entry = new LoyaltyPointEntry
        {
            UserId = userId,
            Kind = LoyaltyEntryKind.Adjustment,
            Points = request.Points,
            CountsForRank = request.CountsForRank,
            OccurredAt = now,
            CreatedAt = now,
            Note = reason,
            CreatedByUserId = currentUser.UserId
        };

        if (request.Points > 0)
        {
            entry.ExpiresAt = LoyaltyWalletRules.ExpiresAt(now,
                await settings.GetIntAsync(BusinessSettingKeys.LoyaltyPointLifetimeMonths, cancellationToken));
        }
        else
        {
            var lots = await LoadLotsAsync(userId, cancellationToken);
            var takes = LoyaltyWalletRules.TakeExactly(lots.Select(ToLot), -request.Points, now)
                ?? throw new BadRequestException(
                    $"Khách chỉ còn {LoyaltyWalletRules.Balance(lots.Select(ToLot), now)} điểm dùng được, không trừ {-request.Points} điểm được.");
            ApplyTakes(lots, takes);
        }

        db.Set<LoyaltyPointEntry>().Add(entry);
        outbox.Add(new LoyaltyPointsAdjusted(userId, request.Points, reason));
        await db.SaveChangesAsync(cancellationToken);

        if (request.CountsForRank)
            await EvaluateAsync(userId, cancellationToken);

        return await GetStatusAsync(userId, cancellationToken);
    }

    // =========================================================
    // s15q: DÙNG ĐIỂM (loyalty-extras A)
    // =========================================================

    public async Task<LoyaltyRedeemOptions> GetRedeemOptionsAsync(int userId, CancellationToken cancellationToken = default)
    {
        var terms = new LoyaltyRedeemRules.Terms(
            await settings.GetIntAsync(BusinessSettingKeys.LoyaltyPointValue, cancellationToken),
            await settings.GetIntAsync(BusinessSettingKeys.LoyaltyMaxRedeemPercent, cancellationToken),
            await settings.GetIntAsync(BusinessSettingKeys.LoyaltyMinRedeemPoints, cancellationToken));
        var enabled = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyRedeemEnabled, cancellationToken) == 1;
        var lots = await db.Set<LoyaltyPointEntry>().AsNoTracking().Where(x => x.UserId == userId && x.Points > 0).ToListAsync(cancellationToken);
        return new LoyaltyRedeemOptions(enabled, LoyaltyWalletRules.Balance(lots.Select(ToLot), Now), terms);
    }

    // ⚙️ Cùng transaction với đơn: lô điểm + LoyaltyAccount.Version (2 đơn song song dùng cùng điểm → bên sau lỗi concurrency,
    // rollback cả đơn). Dòng Redeem không tính hạng; ExpiresAt = hạn sớm nhất của các lô đã dùng (để trả lại không gia hạn điểm).
    public async Task RedeemForOrderAsync(int userId, int orderId, int points, decimal discountAmount, CancellationToken cancellationToken = default)
    {
        if (points <= 0)
            return;

        var now = Now;
        var lots = await LoadLotsAsync(userId, cancellationToken);
        var takes = LoyaltyWalletRules.TakeExactly(lots.Select(ToLot), points, now)
            ?? throw new BadRequestException("Số điểm dùng được đã thay đổi. Vui lòng kiểm tra lại đơn hàng.");

        ApplyTakes(lots, takes);
        await TouchAccountAsync(userId, cancellationToken);
        db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
        {
            UserId = userId,
            Kind = LoyaltyEntryKind.Redeem,
            OrderId = orderId,
            Points = -points,
            BasisAmount = discountAmount,
            CountsForRank = false,
            OccurredAt = now,
            CreatedAt = now,
            ExpiresAt = takes.Select(t => lots.Single(l => l.Id == t.EntryId).ExpiresAt).Min(),
            Note = $"Dùng điểm cho đơn hàng #{orderId}"
        });
    }

    // Trả lại toàn bộ điểm đã dùng (A6). Lô trả lại giữ hạn sớm nhất của điểm đã dùng nhưng còn ít nhất 7 ngày
    // (hủy đơn không làm khách mất điểm ngay; đặt rồi hủy cũng không kéo dài được hạn điểm).
    public async Task ReturnRedeemedAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking()
            .Where(x => x.OrderId == orderId && (x.Kind == LoyaltyEntryKind.Redeem || x.Kind == LoyaltyEntryKind.RedeemReturn
                || x.Kind == LoyaltyEntryKind.RedeemPartReturn))
            .ToListAsync(cancellationToken);
        var redeem = entries.FirstOrDefault(x => x.Kind == LoyaltyEntryKind.Redeem);
        if (redeem == null || entries.Any(x => x.Kind == LoyaltyEntryKind.RedeemReturn))
            return;
        // s15v: phần đã trả khi hủy từng dòng tại quầy không trả lần hai
        var left = -redeem.Points - entries.Where(x => x.Kind == LoyaltyEntryKind.RedeemPartReturn).Sum(x => x.Points);
        if (left <= 0)
            return;

        var now = Now;
        db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
        {
            UserId = redeem.UserId,
            Kind = LoyaltyEntryKind.RedeemReturn,
            OrderId = orderId,
            Points = left,
            BasisAmount = redeem.BasisAmount,
            CountsForRank = false,
            OccurredAt = now,
            CreatedAt = now,
            ExpiresAt = redeem.ExpiresAt is { } at ? (at > now.AddDays(7) ? at : now.AddDays(7)) : null,
            Note = $"Trả lại điểm do đơn hàng #{orderId} bị hủy"
        });
        await TrySaveAsync(cancellationToken);   // unique (OrderId, Kind): xử lý lặp không trả 2 lần
    }

    public async Task<int> ReturnRedeemedPartAsync(int orderId, int points, string key, CancellationToken cancellationToken = default)
    {
        var sourceKey = $"pos-line-cancel:{key}";
        if (points <= 0 || await db.Set<LoyaltyPointEntry>().AnyAsync(x => x.SourceKey == sourceKey, cancellationToken))
            return 0;
        var entries = await db.Set<LoyaltyPointEntry>().AsNoTracking()
            .Where(x => x.OrderId == orderId && (x.Kind == LoyaltyEntryKind.Redeem || x.Kind == LoyaltyEntryKind.RedeemReturn
                || x.Kind == LoyaltyEntryKind.RedeemPartReturn))
            .ToListAsync(cancellationToken);
        var redeem = entries.FirstOrDefault(x => x.Kind == LoyaltyEntryKind.Redeem);
        if (redeem == null || entries.Any(x => x.Kind == LoyaltyEntryKind.RedeemReturn))
            return 0;
        var give = Math.Min(points, -redeem.Points - entries.Where(x => x.Kind == LoyaltyEntryKind.RedeemPartReturn).Sum(x => x.Points));
        if (give <= 0)
            return 0;
        var now = Now;
        // Lô trả lại: cùng luật hạn với trả cả đơn (hạn sớm nhất của điểm đã dùng, còn ít nhất 7 ngày)
        db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
        {
            UserId = redeem.UserId,
            Kind = LoyaltyEntryKind.RedeemPartReturn,
            OrderId = orderId,
            Points = give,
            BasisAmount = 0m,
            CountsForRank = false,
            OccurredAt = now,
            CreatedAt = now,
            ExpiresAt = redeem.ExpiresAt is { } at ? (at > now.AddDays(7) ? at : now.AddDays(7)) : null,
            SourceKey = sourceKey,
            Note = $"Trả lại điểm do hủy một phần đơn hàng #{orderId} tại quầy"
        });
        await TouchAccountAsync(redeem.UserId, cancellationToken);
        return give;
    }

    // C3: nhắc 1 lần trước khi điểm hết hạn (Loyalty.PointExpiryReminderDays), gộp theo khách
    private async Task<int> RemindExpiringPointsAsync(DateTime now, int batchSize, CancellationToken cancellationToken)
    {
        var days = await settings.GetIntAsync(BusinessSettingKeys.LoyaltyPointExpiryReminderDays, cancellationToken);
        if (days <= 0)
            return 0;

        var horizon = now.AddDays(days);
        var lots = await db.Set<LoyaltyPointEntry>()
            .Where(x => x.Points > 0 && (x.SpendableRemaining ?? x.Points) > 0 && x.ExpiryReminderSentAt == null &&
                        x.ExpiresAt != null && x.ExpiresAt > now && x.ExpiresAt <= horizon)
            .OrderBy(x => x.ExpiresAt).Take(batchSize).ToListAsync(cancellationToken);

        foreach (var group in lots.GroupBy(x => x.UserId))
        {
            foreach (var lot in group)
                lot.ExpiryReminderSentAt = now;
            outbox.Add(new LoyaltyPointsExpiring(group.Key, group.Sum(x => x.SpendableRemaining ?? x.Points), group.Min(x => x.ExpiresAt!.Value)));
        }

        if (lots.Count > 0)
            await db.SaveChangesAsync(cancellationToken);
        return lots.Count;
    }

    // Lô quá hạn còn điểm: về 0 + 1 dòng "Hết hạn" mỗi khách (không tính hạng) để khách thấy trong lịch sử
    private async Task<int> ExpirePointsAsync(DateTime now, int batchSize, CancellationToken cancellationToken)
    {
        var userIds = await db.Set<LoyaltyPointEntry>().AsNoTracking()
            .Where(x => x.Points > 0 && (x.SpendableRemaining ?? x.Points) > 0 && x.ExpiresAt != null && x.ExpiresAt <= now)
            .Select(x => x.UserId).Distinct().Take(batchSize).ToListAsync(cancellationToken);

        foreach (var userId in userIds)
        {
            var expired = await db.Set<LoyaltyPointEntry>()
                .Where(x => x.UserId == userId && x.Points > 0 && (x.SpendableRemaining ?? x.Points) > 0 && x.ExpiresAt != null && x.ExpiresAt <= now)
                .ToListAsync(cancellationToken);
            var points = expired.Sum(x => x.SpendableRemaining ?? x.Points);
            foreach (var lot in expired)
                lot.SpendableRemaining = 0;

            await TouchAccountAsync(userId, cancellationToken);
            db.Set<LoyaltyPointEntry>().Add(new LoyaltyPointEntry
            {
                UserId = userId,
                Kind = LoyaltyEntryKind.Expire,
                Points = -points,
                CountsForRank = false,
                OccurredAt = now,
                CreatedAt = now,
                Note = "Điểm hết hạn sử dụng"
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return userIds.Count;
    }

    private async Task<List<LoyaltyRules.Entry>> RankEntriesAsync(int userId, CancellationToken cancellationToken) =>
        await db.Set<LoyaltyPointEntry>().AsNoTracking().Where(x => x.UserId == userId && x.CountsForRank)
            .Select(x => new LoyaltyRules.Entry(x.Points, x.OccurredAt)).ToListAsync(cancellationToken);

    // Lô điểm (dòng dương) của khách, có tracking để cập nhật phần còn lại
    private Task<List<LoyaltyPointEntry>> LoadLotsAsync(int userId, CancellationToken cancellationToken) =>
        db.Set<LoyaltyPointEntry>().Where(x => x.UserId == userId && x.Points > 0).ToListAsync(cancellationToken);

    private static LoyaltyWalletRules.Lot ToLot(LoyaltyPointEntry x) =>
        new(x.Id, x.Points, x.SpendableRemaining, x.ExpiresAt, x.OccurredAt);

    private static void ApplyTakes(List<LoyaltyPointEntry> lots, IEnumerable<LoyaltyWalletRules.Take> takes)
    {
        foreach (var take in takes)
            lots.Single(x => x.Id == take.EntryId).SpendableRemaining = take.RemainingAfter;
    }

    // ⚙️ Khóa lạc quan theo khách: tăng Version trong cùng SaveChanges với thay đổi lô → song song thì bên sau lỗi concurrency
    private async Task TouchAccountAsync(int userId, CancellationToken cancellationToken)
    {
        var account = await db.Set<LoyaltyAccount>().FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        if (account == null)
        {
            db.Set<LoyaltyAccount>().Add(new LoyaltyAccount { UserId = userId, Version = 1, UpdatedAt = Now });
            return;   // tạo trùng song song → unique index chặn
        }

        account.Version++;
        account.UpdatedAt = Now;
    }

    // Tiền hàng khách đã trả (gồm add-on — D6; không phí ship) − phần hàng đã hoàn xong (sổ hoàn tiền)
    private async Task<decimal> NetProductAmountAsync(Order order, CancellationToken cancellationToken)
    {
        var paid = order.OrderItems.Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x));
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
