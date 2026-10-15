using AutoMapper;
using es;

public class CouponService : ICouponService
{
    private readonly IPromotionCouponRepository _couponRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public CouponService(
        IPromotionCouponRepository couponRepository,
        IPromotionRepository promotionRepository,
        IOrderRepository orderRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _couponRepository = couponRepository;
        _promotionRepository = promotionRepository;
        _orderRepository = orderRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }


    public async Task<IEnumerable<CouponResponseDto>> GetAllCoupons(QueryCouponDto dto)
    {
        ValidateCouponQuery(dto);
        var coupons = await _couponRepository.QueryCoupons(dto);
        return _mapper.Map<List<CouponResponseDto>>(coupons);
    }


    public async Task<CouponResponseDetailDto> GetCouponById(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        return _mapper.Map<CouponResponseDetailDto>(coupon);

    }


    public async Task<IEnumerable<OrderResponseDto>> GetCouponOrders(int id)
    {
        validateId(id);
        await EnsureCouponExist(id);
        var orders = await _orderRepository.GetOrdersByCouponIdAsync(id);
        return _mapper.Map<List<OrderResponseDto>>(orders);
    }


    public async Task<CouponResponseDto> CreateCoupon(
        CreateCouponDto dto)
    {
        ValidateCreateCouponDto(dto);
        Normalize(dto);
        var promotion = await _promotionRepository.GetByIdAsync(dto.PromotionId);
        if (promotion == null) throw new NotFoundException("Promotion này không tồn tại.");
        ValidateCouponAgainstPromotion(dto.StartedAt, dto.EndedAt, promotion);
        var coupon = _mapper.Map<PromotionCoupon>(dto);
        coupon.CreatedAt = DateTime.UtcNow;
        await _couponRepository.AddAsync(coupon);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CouponResponseDto>(coupon);
    }


    public async Task<CouponResponseDto> UpdateCoupon(
        int id,
        UpdateCouponDto dto)
    {
        validateId(id);
        var promotion = await _promotionRepository.GetByIdAsync(dto.PromotionId);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        Normalize(dto);
        ValidateUpdateCouponDto(dto);
        ValidateCouponAgainstPromotion(dto.StartedAt, dto.EndedAt, promotion);
        coupon.Code = dto.Code;
        coupon.UsageLimit = dto.UsageLimit;
        coupon.Description = dto.Description ?? string.Empty; // cột NOT NULL (trước đây null → 500)
        coupon.StartedAt = dto.StartedAt;
        coupon.EndedAt = dto.EndedAt;
        coupon.IsActive = dto.IsActive;
        await _couponRepository.UpdateAsync(coupon);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CouponResponseDto>(coupon);
    }


    public async Task DeleteCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if (coupon.UsedCount + coupon.ReservedCount >= 1) throw new BadRequestException("hiện coupon đã được người khác sử dụng, ko thể xóa coupon, chỉ có thể vô hiệu hóa coupon.");
        await _couponRepository.DeleteByIdAsync(id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Coupon đã có lịch sử sử dụng, không thể xóa. Hãy vô hiệu hóa coupon.");
    }

    public async Task ActivateCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if (coupon.IsActive) throw new BadRequestException("coupon đã đc kích hoạt rồi.");
        coupon.IsActive = true;
        await _couponRepository.UpdateAsync(coupon);
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task DeActivateCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if (!coupon.IsActive) throw new BadRequestException("coupon đã bị vô hiệu hóa trước đó r.");
        coupon.IsActive = false;
        await _couponRepository.UpdateAsync(coupon);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ReleaseCouponsAsync(List<int> couponIds)
    {
        foreach (var couponId in couponIds.Distinct())
        {
            var coupon = await _couponRepository.GetByIdAsync(couponId);

            if (coupon != null)
                coupon.UsedCount = Math.Max(0, coupon.UsedCount - 1);
        }
    }

    // Điều kiện để user được dùng coupon (cùng rule với CheckoutReconcile)
    private async Task ValidateCoupon(PromotionCoupon coupon, int userId)
    {
        var now = DateTime.UtcNow;
        if (!coupon.IsActive) throw new BadRequestException("coupon này đã bị admin vô hiệu hóa.Bạn ko thể sử dụng được.");
        if (!coupon.Promotion.IsActive) throw new BadRequestException("Chương trình khuyến mãi của coupon đã bị vô hiệu hóa.");
        if (coupon.StartedAt > now) throw new BadRequestException("Hiện đang là thời điểm coupon chưa có hiệu lực.");
        if (coupon.EndedAt.HasValue && coupon.EndedAt.Value < now) throw new BadRequestException("Coupon đã hết hạn");
        if (coupon.UsageLimit.HasValue && coupon.UsedCount + coupon.ReservedCount >= coupon.UsageLimit.Value) throw new BadRequestException("Coupon đã hết lượt sử dụng.");
        if (await _couponRepository.HasUserUsedCouponAsync(coupon.Id, userId)) throw new BadRequestException("Bạn đã từng sử dụng coupon này 1 lần, không thể sử dụng lại.");
    }

    private async Task<PromotionCoupon> GetCouponForCheckoutAsync(int couponId)
    {
        validateId(couponId);
        var coupons = await _couponRepository.GetByCouponIdsAsync([couponId]);
        var coupon = coupons.FirstOrDefault();
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        return coupon;
    }

    public async Task<UserAppliedPromotionCache> ValidateCouponApplicationAsync(
        int couponId,
        CheckoutSession session)
    {
        if (session.UserAppliedPromotions?.Any(x => x.CouponId == couponId) == true)
            throw new BadRequestException("Coupon này đã được áp dụng cho đơn hàng.");

        var coupon = await GetCouponForCheckoutAsync(couponId);
        await ValidateCoupon(coupon, _currentUserService.UserId);

        return PromotionSnapshotMapper.ToUserAppliedCache(coupon);
    }

    public Task<UserAppliedPromotionCache> ValidateCouponRemoveAsync(
        int couponId,
        CheckoutSession session)
    {
        var applied = session.UserAppliedPromotions?
            .FirstOrDefault(x => x.CouponId == couponId);

        if (applied == null)
            throw new BadRequestException("Coupon này chưa được áp dụng cho đơn hàng.");

        return Task.FromResult(applied);
    }

    // Nạp lại các coupon đang áp dụng; coupon không còn hợp lệ sẽ bị loại khỏi checkout.
    public async Task<List<UserAppliedPromotionCache>> RecalculateCheckoutCouponsAsync(
        List<int> couponIds,
        CheckoutSession session)
    {
        var coupons = await _couponRepository.GetByCouponIdsAsync(couponIds);
        var userId = _currentUserService.UserId;
        var result = new List<UserAppliedPromotionCache>();

        foreach (var coupon in coupons)
        {
            try
            {
                await ValidateCoupon(coupon, userId);
            }
            catch (BadRequestException)
            {
                continue;
            }

            result.Add(PromotionSnapshotMapper.ToUserAppliedCache(coupon));
        }

        return result;
    }


    private void Normalize(CreateCouponDto dto)
    {
        dto.Code = dto.Code.Trim().ToUpperInvariant();
        dto.Description = string.IsNullOrEmpty(dto.Description) ?
                            null : dto.Description.Trim();
    }
    private void Normalize(UpdateCouponDto dto)
    {
        dto.Code = dto.Code.Trim().ToUpperInvariant();
        dto.Description = string.IsNullOrEmpty(dto.Description) ?
                            null : dto.Description.Trim();
    }
    private static readonly HashSet<string> AllowSortField = new(StringComparer.OrdinalIgnoreCase)
   {
       "UsageLimit",
       "UsedCount",
       "StartedAt",
       "EndedAt"
   };

    private void ValidateCouponQuery(QueryCouponDto dto)
    {
        if (dto.FromDate.HasValue && dto.ToDate.HasValue)
        {
            if (dto.FromDate >= dto.ToDate) throw new BadRequestException("Khung thời gian không khả dụng.");
        }

        if (!string.IsNullOrEmpty(dto.SortBy))
        {
            if (!AllowSortField.Contains(dto.SortBy)) throw new BadRequestException("đối tượng sort ko hợp lệ.");
        }

        if (dto.CurrentPage < 1) throw new BadRequestException("currentpage ko hợp lệ.");
        if (dto.PageSize < 0 || dto.PageSize > 100) throw new BadRequestException("pageSize không hợp lệ, trong khoảng (1-100) mà thôi.");
    }

    private void validateId(int id)
    {
        if (id < 0) throw new BadRequestException("Id không được âm.");
    }

    private async Task EnsureCouponExist(int CouponId)
    {
        var coupon = await _couponRepository.GetByIdAsync(CouponId);
        if (coupon == null) throw new NotFoundException("coupon này không tồn tại.");
    }
    private void ValidateCreateCouponDto(CreateCouponDto dto)
    {
        if (string.IsNullOrEmpty(dto.Code)) throw new BadRequestException("coupon code không thể để trống.");
        if (dto.UsageLimit < 0) throw new BadRequestException("usage limit ko thể là số âm.");
        if (dto.StartedAt == default) throw new BadRequestException("Hãy xác định thời gian coupon bắt đầu có hiệu lực");
        if (dto.EndedAt.HasValue && dto.EndedAt == default) throw new BadRequestException("Hãy xác đinh thời gian kết thúc của coupon.");
    }
    private void ValidateUpdateCouponDto(UpdateCouponDto dto)
    {
        if (string.IsNullOrEmpty(dto.Code)) throw new BadRequestException("coupon code không thể để trống.");
        if (dto.UsageLimit < 0) throw new BadRequestException("usage limit ko thể là số âm.");
        if (dto.StartedAt == default) throw new BadRequestException("Hãy xác định thời gian coupon bắt đầu có hiệu lực");
        if (dto.EndedAt.HasValue && dto.EndedAt == default) throw new BadRequestException("Hãy xác đinh thời gian kết thúc của coupon.");
    }
    private void ValidateCouponAgainstPromotion(DateTime startedAt, DateTime? endedAt, Promotion? promotion)
    {
        if (promotion == null) throw new NotFoundException("Promotion này không tồn tại.");
        if (startedAt < promotion.StartedAt) throw new BadRequestException("thời gian bắt đầu có hiệu lực của coupon phải sau thời gian bắt đầu của promotion");
        if (promotion.EndedAt.HasValue)
        {
            if (endedAt == null) throw new BadRequestException("coupon phải có thời hạn kết thúc nếu promotion có thời hạn kết thúc.");
            if (endedAt > promotion.EndedAt) throw new BadRequestException("Thời gian kết thúc của coupon không được lớn hơn promotion.");
        }
    }

   public async Task<List<CouponChange>>
    CheckoutReconcile(
        List<CouponReconcileInput> inputs)
{
    if (inputs.Count == 0)
    {
        return [];
    }

    var couponIds =
        inputs
            .Select(x => x.PromotionCouponId)
            .Distinct()
            .ToList();

    var coupons =
        await _couponRepository
            .GetForCheckoutReconcileAsync(
                couponIds);

    var couponDictionary =
        coupons.ToDictionary(x => x.Id);

    var changes =
        new List<CouponChange>();

    var now = DateTime.UtcNow;

    foreach (var input in inputs)
    {
        // =========================
        // NOT FOUND
        // =========================

        if (!couponDictionary.TryGetValue(
                input.PromotionCouponId,
                out var coupon))
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.NotFound,

                PromotionCouponId =
                    input.PromotionCouponId,

                PromotionId =
                    input.PromotionId,

                Message =
                    "Coupon no longer exists."
            });

            continue;
        }

        // =========================
        // PROMOTION CHANGED
        // =========================

        if (coupon.PromotionId !=
            input.PromotionId)
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.PromotionChanged,

                PromotionCouponId =
                    coupon.Id,

                PromotionId =
                    coupon.PromotionId,

                OldValue =
                    input.PromotionId.ToString(),

                NewValue =
                    coupon.PromotionId.ToString(),

                Message =
                    "Coupon promotion has changed."
            });

            continue;
        }

        // =========================
        // COUPON INACTIVE
        // =========================

        if (!coupon.IsActive)
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.Inactive,

                PromotionCouponId =
                    coupon.Id,

                PromotionId =
                    coupon.PromotionId,

                OldValue =
                    "Active",

                NewValue =
                    "Inactive",

                Message =
                    "Coupon is inactive."
            });

            continue;
        }

        // =========================
        // PROMOTION INACTIVE
        // =========================

        if (!coupon.Promotion.IsActive)
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.PromotionChanged,

                PromotionCouponId =
                    coupon.Id,

                PromotionId =
                    coupon.PromotionId,

                OldValue =
                    "Active",

                NewValue =
                    "Inactive",

                Message =
                    "Coupon promotion is inactive."
            });

            continue;
        }

        // =========================
        // NOT STARTED
        // =========================

        if (coupon.StartedAt > now)
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.NotStarted,

                PromotionCouponId =
                    coupon.Id,

                PromotionId =
                    coupon.PromotionId,

                OldValue =
                    input.StartedAt.ToString("O"),

                NewValue =
                    coupon.StartedAt.ToString("O"),

                Message =
                    "Coupon has not started yet."
            });

            continue;
        }

        // =========================
        // EXPIRED
        // =========================

        if (coupon.EndedAt.HasValue &&
            coupon.EndedAt.Value < now)
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.Expired,

                PromotionCouponId =
                    coupon.Id,

                PromotionId =
                    coupon.PromotionId,

                OldValue =
                    input.EndedAt?
                        .ToString("O"),

                NewValue =
                    coupon.EndedAt?
                        .ToString("O"),

                Message =
                    "Coupon has expired."
            });

            continue;
        }

        // =========================
        // USAGE LIMIT
        // =========================

        if (coupon.UsageLimit.HasValue &&
            coupon.UsedCount >=
                coupon.UsageLimit.Value)
        {
            changes.Add(new CouponChange
            {
                Type =
                    CouponChangeType.UsageLimitReached,

                PromotionCouponId =
                    coupon.Id,

                PromotionId =
                    coupon.PromotionId,

                OldValue =
                    $"{input.UsedCount}/{input.UsageLimit}",

                NewValue =
                    $"{coupon.UsedCount}/{coupon.UsageLimit}",

                Message =
                    "Coupon usage limit has been reached."
            });
        }
    }

    return changes;
}
}