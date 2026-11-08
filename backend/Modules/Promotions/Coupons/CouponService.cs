using AutoMapper;
using es;

public class CouponService : ICouponService
{
    private readonly IPromotionCouponRepository _couponRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public CouponService(
        IPromotionCouponRepository couponRepository,
        IPromotionRepository promotionRepository,
        IOrderRepository orderRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _couponRepository = couponRepository;
        _promotionRepository = promotionRepository;
        _orderRepository = orderRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<PagedResult<CouponResponseDto>> GetAllCoupons(QueryCouponDto dto)
    {
        ValidateCouponQuery(dto);
        var page = await _couponRepository.QueryCoupons(dto);
        return new PagedResult<CouponResponseDto>
        {
            Items = _mapper.Map<List<CouponResponseDto>>(page.Items),
            TotalItems = page.TotalItems,
            TotalPages = page.TotalPages,
            CurrentPage = page.CurrentPage,
            PageSize = page.PageSize
        };
    }

    public async Task<CouponResponseDetailDto> GetCouponById(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("Không tìm thấy coupon.");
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
        if (promotion == null) throw new NotFoundException("Không tìm thấy chương trình khuyến mãi.");
        PromotionCodeRules.EnsureAcceptsCodes(promotion);
        ValidateCouponAgainstPromotion(dto.StartedAt, dto.EndedAt, promotion);
        await EnsureCodeAvailableAsync(dto.Code, null);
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
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("Không tìm thấy coupon.");
        // Trước s15h: thời hạn được kiểm theo promotion trong request nhưng coupon vẫn thuộc promotion cũ →
        // gửi id một promotion dài hơn là lách được giới hạn. Coupon không đổi promotion (đã có lượt dùng / đơn).
        if (dto.PromotionId != 0 && dto.PromotionId != coupon.PromotionId)
            throw new BadRequestException("Không thể chuyển coupon sang chương trình khuyến mãi khác. Hãy tạo coupon mới.");
        var promotion = await _promotionRepository.GetByIdAsync(coupon.PromotionId);
        Normalize(dto);
        ValidateUpdateCouponDto(dto);
        ValidateCouponAgainstPromotion(dto.StartedAt, dto.EndedAt, promotion);
        await EnsureCodeAvailableAsync(dto.Code, id);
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
        if (coupon == null) throw new NotFoundException("Không tìm thấy coupon.");
        if (coupon.UsedCount + coupon.ReservedCount >= 1) throw new BadRequestException("Coupon đã có người dùng nên không xóa được, chỉ tắt được.");
        await _couponRepository.DeleteByIdAsync(id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Coupon đã có lịch sử sử dụng, không thể xóa. Hãy vô hiệu hóa coupon.");
    }

    public async Task ActivateCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("Không tìm thấy coupon.");
        if (coupon.IsActive) throw new BadRequestException("Coupon đang bật rồi.");
        coupon.IsActive = true;
        await _couponRepository.UpdateAsync(coupon);
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task DeActivateCoupon(int id)
    {
        validateId(id);
        var coupon = await _couponRepository.GetByIdAsync(id);
        if (coupon == null) throw new NotFoundException("Không tìm thấy coupon.");
        if (!coupon.IsActive) throw new BadRequestException("Coupon đang tắt rồi.");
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

    // Mã duy nhất (khách gõ mã để áp): trùng → 409; unique index IX_PromotionCoupons_Code chặn tranh chấp đồng thời
    private async Task EnsureCodeAvailableAsync(string code, int? exceptId)
    {
        if (await _couponRepository.CodeExistsAsync(code, exceptId))
            throw new ConflictException("Mã coupon đã tồn tại.");
    }

    private void Normalize(CreateCouponDto dto)
    {
        dto.Code = CouponCodes.Normalize(dto.Code);
        dto.Description = string.IsNullOrEmpty(dto.Description) ?
                            null : dto.Description.Trim();
    }
    private void Normalize(UpdateCouponDto dto)
    {
        dto.Code = CouponCodes.Normalize(dto.Code);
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
            if (!AllowSortField.Contains(dto.SortBy)) throw new BadRequestException("Cột sắp xếp không hợp lệ.");
        }

        if (dto.CurrentPage < 1) throw new BadRequestException("Số trang không hợp lệ.");
        if (dto.PageSize < 1 || dto.PageSize > 100) throw new BadRequestException("pageSize không hợp lệ, trong khoảng (1-100) mà thôi.");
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
        if (dto.Code.Trim().Length > CouponCodes.MaxLength) throw new BadRequestException($"Mã coupon tối đa {CouponCodes.MaxLength} ký tự.");
        if (dto.UsageLimit < 0) throw new BadRequestException("Số lượt dùng tối đa không được âm.");
        if (dto.StartedAt == default) throw new BadRequestException("Hãy xác định thời gian coupon bắt đầu có hiệu lực");
        if (dto.EndedAt.HasValue && dto.EndedAt == default) throw new BadRequestException("Hãy xác đinh thời gian kết thúc của coupon.");
    }
    private void ValidateUpdateCouponDto(UpdateCouponDto dto)
    {
        if (string.IsNullOrEmpty(dto.Code)) throw new BadRequestException("coupon code không thể để trống.");
        if (dto.Code.Trim().Length > CouponCodes.MaxLength) throw new BadRequestException($"Mã coupon tối đa {CouponCodes.MaxLength} ký tự.");
        if (dto.UsageLimit < 0) throw new BadRequestException("Số lượt dùng tối đa không được âm.");
        if (dto.StartedAt == default) throw new BadRequestException("Hãy xác định thời gian coupon bắt đầu có hiệu lực");
        if (dto.EndedAt.HasValue && dto.EndedAt == default) throw new BadRequestException("Hãy xác đinh thời gian kết thúc của coupon.");
    }
    private void ValidateCouponAgainstPromotion(DateTime startedAt, DateTime? endedAt, Promotion? promotion)
    {
        if (promotion == null) throw new NotFoundException("Không tìm thấy chương trình khuyến mãi.");
        if (startedAt < promotion.StartedAt) throw new BadRequestException("Coupon không được bắt đầu trước khuyến mãi.");
        if (promotion.EndedAt.HasValue)
        {
            if (endedAt == null) throw new BadRequestException("Khuyến mãi có ngày kết thúc nên coupon phải có ngày kết thúc.");
            if (endedAt > promotion.EndedAt) throw new BadRequestException("Coupon không được kết thúc sau khuyến mãi.");
        }
    }

}