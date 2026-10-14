using ef;
using es;
using Microsoft.EntityFrameworkCore;

public interface IPromotionUsageRepository : IBaseRepository<PromotionUsageReservation>
{
    Task<List<PromotionUsageReservation>> GetByOrderIdAsync(int orderId);

    Task<List<int>> GetOrderIdsWithReservedUsageAsync(int take);

    // Đổi trạng thái có điều kiện (WHERE Status = from): false = đã bị request khác đổi trước
    Task<bool> TryTransitionAsync(
        int reservationId,
        PromotionUsageStatus from,
        PromotionUsageStatus to,
        string reason,
        DateTime now);

    // Bộ đếm cập nhật nguyên tử trong DB (UPDATE ... WHERE còn lượt), không đọc-sửa-ghi
    Task<bool> TryReservePromotionAsync(int promotionId);
    Task<bool> TryReserveVoucherAsync(int voucherId);
    Task<bool> TryMarkUserVoucherUsedAsync(int userVoucherId, DateTime now);
    Task<bool> TryReserveCouponAsync(int couponId);

    Task ConsumeCountersAsync(PromotionUsageReservation reservation);
    Task ReleaseCountersAsync(PromotionUsageReservation reservation);

    Task AddEventAsync(PromotionUsageEvent usageEvent);
}

public class PromotionUsageRepository
    : BaseRepository<PromotionUsageReservation>, IPromotionUsageRepository
{
    public PromotionUsageRepository(StoreDbContext context)
        : base(context)
    { }

    public async Task<List<PromotionUsageReservation>> GetByOrderIdAsync(int orderId)
    {
        return await _dbSet
            .Include(x => x.Items)
            .Where(x => x.OrderId == orderId)
            .ToListAsync();
    }

    public async Task<List<int>> GetOrderIdsWithReservedUsageAsync(int take)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.Status == PromotionUsageStatus.Reserved)
            .Select(x => x.OrderId)
            .Distinct()
            .OrderBy(x => x)
            .Take(take)
            .ToListAsync();
    }

    public async Task<bool> TryTransitionAsync(
        int reservationId,
        PromotionUsageStatus from,
        PromotionUsageStatus to,
        string reason,
        DateTime now)
    {
        var affected = await _dbSet
            .Where(x => x.Id == reservationId && x.Status == from)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, to)
                .SetProperty(x => x.ResolvedAt, now)
                .SetProperty(x => x.LastReason, reason));

        return affected == 1;
    }

    public async Task<bool> TryReservePromotionAsync(int promotionId)
    {
        var affected = await _storeDbContext.Set<Promotion>()
            .Where(x =>
                x.Id == promotionId &&
                (x.UsageLimit == null || x.UsageLimit <= 0 || x.UsedCount + x.Reserve < x.UsageLimit))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Reserve, x => x.Reserve + 1));

        return affected == 1;
    }

    public async Task<bool> TryReserveVoucherAsync(int voucherId)
    {
        var affected = await _storeDbContext.Set<PromotionVoucher>()
            .Where(x =>
                x.Id == voucherId &&
                (x.UsageLimit <= 0 || x.UsedCount + x.ReserveQuantity < x.UsageLimit))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.ReserveQuantity, x => x.ReserveQuantity + 1));

        return affected == 1;
    }

    public async Task<bool> TryMarkUserVoucherUsedAsync(int userVoucherId, DateTime now)
    {
        var affected = await _storeDbContext.Set<UserVoucher>()
            .Where(x => x.Id == userVoucherId && !x.IsUsed)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.IsUsed, true)
                .SetProperty(x => x.UsedAt, now));

        return affected == 1;
    }

    public async Task<bool> TryReserveCouponAsync(int couponId)
    {
        var affected = await _storeDbContext.Set<PromotionCoupon>()
            .Where(x =>
                x.Id == couponId &&
                (x.UsageLimit == null || x.UsedCount + x.ReservedCount < x.UsageLimit))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.ReservedCount, x => x.ReservedCount + 1));

        return affected == 1;
    }

    public async Task AddEventAsync(PromotionUsageEvent usageEvent)
    {
        await _storeDbContext.Set<PromotionUsageEvent>().AddAsync(usageEvent);
    }

    // Reserved -> Consumed: chuyển 1 lượt giữ chỗ thành đã dùng
    public async Task ConsumeCountersAsync(PromotionUsageReservation reservation)
    {
        await _storeDbContext.Set<Promotion>()
            .Where(x => x.Id == reservation.PromotionId && x.Reserve > 0)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Reserve, x => x.Reserve - 1)
                .SetProperty(x => x.UsedCount, x => x.UsedCount + 1));

        if (reservation.PromotionVoucherId.HasValue)
        {
            await _storeDbContext.Set<PromotionVoucher>()
                .Where(x => x.Id == reservation.PromotionVoucherId.Value && x.ReserveQuantity > 0)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ReserveQuantity, x => x.ReserveQuantity - 1)
                    .SetProperty(x => x.UsedCount, x => x.UsedCount + 1));
        }

        if (reservation.PromotionCouponId.HasValue)
        {
            await _storeDbContext.Set<PromotionCoupon>()
                .Where(x => x.Id == reservation.PromotionCouponId.Value && x.ReservedCount > 0)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ReservedCount, x => x.ReservedCount - 1)
                    .SetProperty(x => x.UsedCount, x => x.UsedCount + 1));
        }
    }

    // Reserved -> Released: trả lượt giữ chỗ; voucher của user được dùng lại
    public async Task ReleaseCountersAsync(PromotionUsageReservation reservation)
    {
        await _storeDbContext.Set<Promotion>()
            .Where(x => x.Id == reservation.PromotionId && x.Reserve > 0)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Reserve, x => x.Reserve - 1));

        if (reservation.PromotionVoucherId.HasValue)
        {
            await _storeDbContext.Set<PromotionVoucher>()
                .Where(x => x.Id == reservation.PromotionVoucherId.Value && x.ReserveQuantity > 0)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ReserveQuantity, x => x.ReserveQuantity - 1));
        }

        if (reservation.UserVoucherId.HasValue)
        {
            await _storeDbContext.Set<UserVoucher>()
                .Where(x => x.Id == reservation.UserVoucherId.Value)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.IsUsed, false)
                    .SetProperty(x => x.UsedAt, (DateTime?)null));
        }

        if (reservation.PromotionCouponId.HasValue)
        {
            await _storeDbContext.Set<PromotionCoupon>()
                .Where(x => x.Id == reservation.PromotionCouponId.Value && x.ReservedCount > 0)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ReservedCount, x => x.ReservedCount - 1));
        }
    }
}
