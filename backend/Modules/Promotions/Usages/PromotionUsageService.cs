using es;

public interface IPromotionUsageService
{
    // Đặt hàng: giữ chỗ mọi promotion đã áp dụng (tự động/voucher/coupon). Hết lượt -> BadRequest.
    Task ReserveForOrderAsync(
        Order order,
        PromotionEvaluationResultDto evaluation,
        IReadOnlyCollection<PromotionVoucher> vouchers,
        IReadOnlyCollection<PromotionCoupon> coupons);

    Task<bool> HasReservationsAsync(int orderId);

    // Order bị hủy: trả mọi lượt còn đang giữ chỗ
    Task ReleaseAllAsync(int orderId, string reason);

    // Chốt các lượt có mọi item áp lên đã chốt (Consume) hoặc đã bị trả hết (Release)
    Task SettleAsync(Order order, ISet<int> orderItemIdsWithOpenAfterSale, string reason);
}

// Mọi hàm ghi bộ đếm bằng UPDATE nguyên tử nên phải chạy trong transaction của caller
// (rollback cùng order/after-sale nếu nghiệp vụ lỗi). Chuyển trạng thái có điều kiện
// (WHERE Status = Reserved) nên gọi lặp lại / chạy song song không trừ/cộng bộ đếm 2 lần.
public class PromotionUsageService : IPromotionUsageService
{
    private readonly IPromotionUsageRepository _usageRepository;
    private readonly IUserVoucherRepository _userVoucherRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public PromotionUsageService(
        IPromotionUsageRepository usageRepository,
        IUserVoucherRepository userVoucherRepository,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _usageRepository = usageRepository;
        _userVoucherRepository = userVoucherRepository;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    public async Task ReserveForOrderAsync(
        Order order,
        PromotionEvaluationResultDto evaluation,
        IReadOnlyCollection<PromotionVoucher> vouchers,
        IReadOnlyCollection<PromotionCoupon> coupons)
    {
        EnsureTransaction();

        var now = Now();
        var paidItems = order.OrderItems.Where(x => !x.IsFreeLine).ToList();

        // promotionId -> các order item nó áp lên
        var coverage = new Dictionary<int, HashSet<int>>();

        foreach (var itemResult in evaluation.Items)
        {
            var orderItemIds = paidItems
                .Where(x => x.ProductVariantID == itemResult.ProductVariantId)
                .Select(x => x.Id);

            foreach (var promotion in itemResult.Promotions)
            {
                AddCoverage(coverage, promotion.PromotionId, orderItemIds);
            }
        }

        foreach (var promotion in evaluation.Order?.Promotions ?? [])
        {
            AddCoverage(coverage, promotion.PromotionId, paidItems.Select(x => x.Id));
        }

        foreach (var (promotionId, orderItemIds) in coverage.OrderBy(x => x.Key))
        {
            var voucher = vouchers.FirstOrDefault(x => x.PromotionId == promotionId);
            var coupon = coupons.FirstOrDefault(x => x.PromotionId == promotionId);

            var reservation = new PromotionUsageReservation
            {
                OrderId = order.Id,
                UserId = OrderCustomer.RequireUserId(order),
                PromotionId = promotionId,
                Kind = voucher != null
                    ? PromotionUsageKind.Voucher
                    : coupon != null
                        ? PromotionUsageKind.Coupon
                        : PromotionUsageKind.Automatic,
                PromotionVoucherId = voucher?.Id,
                PromotionCouponId = coupon?.Id,
                Status = PromotionUsageStatus.Reserved,
                CreatedAt = now,
                LastReason = "Đặt hàng",
                Items = orderItemIds
                    .OrderBy(x => x)
                    .Select(x => new PromotionUsageReservationItem { OrderItemId = x })
                    .ToList()
            };

            if (!await _usageRepository.TryReservePromotionAsync(promotionId))
            {
                throw new BadRequestException(
                    "Chương trình khuyến mãi đã hết lượt sử dụng, vui lòng checkout lại.");
            }

            if (voucher != null)
            {
                if (!await _usageRepository.TryReserveVoucherAsync(voucher.Id))
                {
                    throw new BadRequestException(
                        "Voucher đã hết lượt sử dụng, vui lòng checkout lại.");
                }

                var userVoucher =
                    await _userVoucherRepository.GetByUserIdAndVoucherIdAsync(OrderCustomer.RequireUserId(order), voucher.Id)
                    ?? throw new BadRequestException("Bạn không sở hữu voucher này.");

                // Cùng 1 voucher của user không được dùng cho 2 order đặt song song
                if (!await _usageRepository.TryMarkUserVoucherUsedAsync(userVoucher.Id, now))
                {
                    throw new BadRequestException("Bạn đã sử dụng voucher này.");
                }

                reservation.UserVoucherId = userVoucher.Id;
            }

            if (coupon != null &&
                !await _usageRepository.TryReserveCouponAsync(coupon.Id))
            {
                throw new BadRequestException(
                    "Coupon đã hết lượt sử dụng, vui lòng checkout lại.");
            }

            reservation.Events.Add(new PromotionUsageEvent
            {
                FromStatus = null,
                ToStatus = PromotionUsageStatus.Reserved,
                Reason = "Đặt hàng",
                CreatedAt = now
            });

            await _usageRepository.AddAsync(reservation);
        }
    }

    public async Task<bool> HasReservationsAsync(int orderId)
    {
        return (await _usageRepository.GetByOrderIdAsync(orderId)).Count > 0;
    }

    public async Task ReleaseAllAsync(int orderId, string reason)
    {
        EnsureTransaction();

        var reservations = await _usageRepository.GetByOrderIdAsync(orderId);

        foreach (var reservation in reservations.Where(x => x.Status == PromotionUsageStatus.Reserved))
        {
            await TransitionAsync(reservation, PromotionUsageStatus.Released, reason);
        }
    }

    public async Task SettleAsync(
        Order order,
        ISet<int> orderItemIdsWithOpenAfterSale,
        string reason)
    {
        EnsureTransaction();

        var reservations = await _usageRepository.GetByOrderIdAsync(order.Id);
        var orderItems = order.OrderItems.ToDictionary(x => x.Id);

        foreach (var reservation in reservations.Where(x => x.Status == PromotionUsageStatus.Reserved))
        {
            var covered = reservation.Items
                .Select(x => orderItems.GetValueOrDefault(x.OrderItemId))
                .OfType<OrderItem>()
                .ToList();

            var decision = OrderItemLifecycleRules.Decide(covered, orderItemIdsWithOpenAfterSale);

            switch (decision)
            {
                case PromotionUsageDecision.Consume:
                    await TransitionAsync(
                        reservation,
                        PromotionUsageStatus.Consumed,
                        $"{reason}: mọi sản phẩm áp dụng đã chốt, khách giữ lại hàng");
                    break;

                case PromotionUsageDecision.Release:
                    await TransitionAsync(
                        reservation,
                        PromotionUsageStatus.Released,
                        $"{reason}: mọi sản phẩm áp dụng đã được trả");
                    break;
            }
        }
    }

    private async Task TransitionAsync(
        PromotionUsageReservation reservation,
        PromotionUsageStatus to,
        string reason)
    {
        var now = Now();

        if (!await _usageRepository.TryTransitionAsync(
                reservation.Id,
                PromotionUsageStatus.Reserved,
                to,
                reason,
                now))
        {
            // Request khác đã chốt trước: không đụng bộ đếm lần nữa
            return;
        }

        if (to == PromotionUsageStatus.Consumed)
            await _usageRepository.ConsumeCountersAsync(reservation);
        else
            await _usageRepository.ReleaseCountersAsync(reservation);

        await _usageRepository.AddEventAsync(new PromotionUsageEvent
        {
            PromotionUsageReservationId = reservation.Id,
            FromStatus = PromotionUsageStatus.Reserved,
            ToStatus = to,
            Reason = reason,
            CreatedAt = now
        });
    }

    private static void AddCoverage(
        Dictionary<int, HashSet<int>> coverage,
        int promotionId,
        IEnumerable<int> orderItemIds)
    {
        if (!coverage.TryGetValue(promotionId, out var set))
        {
            set = [];
            coverage[promotionId] = set;
        }

        set.UnionWith(orderItemIds);
    }

    private void EnsureTransaction()
    {
        if (!_unitOfWork.HasActiveTransaction)
        {
            throw new InvalidOperationException(
                "PromotionUsageService phải được gọi trong transaction của nghiệp vụ.");
        }
    }

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;
}
