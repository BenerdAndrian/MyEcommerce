using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

public class CouponService : ICouponService
{
    public CouponService()
    {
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
        coupon.Description = dto.Description;
        coupon.StartedAt = dto.StartedAt;
        coupon.EndedAt = dto.EndedAt;
        coupon.IsActive = dto.IsActive;
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CouponResponseDto>(coupon);
    }


    public async Task DeleteCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if (coupon.UsedCount >= 1) throw new BadRequestException("hiện coupon đã được người khác sử dụng, ko thể xóa coupon, chỉ có thể vô hiệu hóa coupon.");
        await _couponRepository.DeleteByIdAsync(id);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ActivateCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if (coupon.IsActive) throw new BadRequestException("coupon đã đc kích hoạt rồi.");
        coupon.IsActive = true;
    }
    public async Task DeActivateCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if (!coupon.IsActive) throw new BadRequestException("coupon đã bị vô hiệu hóa trước đó r.");
        coupon.IsActive = false;
    }
    private async Task ValidateCoupon(int couponId,int userId)
    {
        validateId(couponId);
        var coupon = await _couponRepository.GetByIdAsync(couponId);
        if (coupon == null) throw new NotFoundException("không tìm thấy coupon");
        if(!coupon.IsActive) throw new BadRequestException("coupon này đã bị admin vô hiệu hóa.Bạn ko thể sử dụng được.");
        if(coupon.StartAt > DateTime.UtcNow) throw new BadRequestException("Hiện đang là thời điểm coupon chưa có hiệu lực.");
        if(coupon.EndedAt < DateTime.UtcNow) throw new BadRequestException("Coupon đã hết hạn");
        if(coupon.UsedCount == coupon.UsageLimit) throw new BadRequestException("Coupon đã hết lượt sử dụng.");
        var userOrder = await _orderRepository.GetUserOrderUsedCoupon(couponId,userId);
        if(userOrder!=null) throw new BadRequestException("Bạn đã từng sử dụng coupon này 1 lần, không thể sử dụng lại.");
        
    }

    //cập nhật coupon đã đc sử dụng usedCount++
    public async Task RedeemCoupon()
    {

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

    private void isPromotionExist(int PromotionId)
    {
        var promotion = await _promotionRepository.GetByIdAsync(PromotionId);
        if (promotion == null) throw new NotFoundException("Promotion này không tồn tại.");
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
    private void ValidateCouponAgainstPromotion(DateTime startedAt, DateTime endedAt, Promotion promotion)
    {
        if (startedAt >= promotion.StartedAt) throw new BadRequestException("thời gian bắt đầu có hiệu lực của coupon phải sau thời gian bắt đầu của promotion");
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
        await _promotionCouponRepository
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