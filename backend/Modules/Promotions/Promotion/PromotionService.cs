using System.Text.Json;
using AutoMapper;
using es;

public class PromotionService : IPromotionService
{
    private readonly IPromotionRepository _promotionRepository;
    private readonly PromotionChannelContext _channel;
    private readonly IOrderRepository _orderRepository;
    private readonly IUserRepository _userRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IVoucherRepository _voucherRepository;
    private readonly IPromotionCouponRepository _couponRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    private static readonly HashSet<string> AllowedSortFields =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "PromotionId",
            "PromotionCode",
            "PromotionName",
            "UsedCount",
            "CreatedAt"
        };

    public PromotionService(
        PromotionChannelContext channel,
        IPromotionRepository promotionRepository,
        IOrderRepository orderRepository,
        IVoucherRepository voucherRepository,
        IPromotionCouponRepository couponRepository,
        IUserRepository userRepository,
        IProductVariantRepository productVariantRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _userRepository = userRepository;
        _productVariantRepository = productVariantRepository;
        _promotionRepository = promotionRepository;
        _channel = channel;
        _orderRepository = orderRepository;
        _voucherRepository = voucherRepository;
        _couponRepository = couponRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    // =====================================================
    // GET ALL
    // =====================================================

    public async Task<PagedResult<PromotionResponseDto>>
        GetAllPromotions(QueryPromotionDto dto)
    {
        ValidateQuery(dto);

        return await _promotionRepository
            .GetAllPromotions(dto);
    }

    // =====================================================
    // GET DETAIL
    // =====================================================

    public async Task<PromotionDetailResponseDto>
        GetPromotionById(int id)
    {
        ValidateId(id);

        var promotion =
            await _promotionRepository
                .GetPromotionById(id);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Không tìm thấy khuyến mãi.");
        }

        var detail = _mapper.Map<PromotionDetailResponseDto>(promotion);
        detail.NeedsActiveCode = PromotionCodeRules.NeedsActiveCode(
            promotion.IsUserAppliedPromotion, PromotionCodeRules.HasUsableCode(promotion, DateTime.UtcNow));
        return detail;
    }

    // =====================================================
    // CREATE
    // =====================================================

   public async Task<PromotionResponseDto>
    CreatePromotion(CreatePromotionDto dto)
{
    Normalize(dto);

    ValidatePromotionInfo(
        dto.UsageLimit,
        dto.Priority,
        dto.IsUnlimitedValidationTime,
        dto.StartedAt,
        dto.EndedAt);

    ValidateTargets(
        dto.PromotionTargets);

    ValidateRules(
        dto.PromotionRules!,
        dto.PromotionTargets,
        dto.LogicalOperator);
    await EnsureRankRulesExistAsync(dto.PromotionRules);

    ValidateRewards(
        dto.PromotionRewards);

    await ResolveGiftVariantsAsync(
        dto.PromotionRewards,
        dto.PromotionTargets);

    if (await _promotionRepository
        .PromotionCodeExistsAsync(
            dto.PromotionCode))
    {
        throw new ConflictException(
            "Mã khuyến mãi đã tồn tại.");
    }

    if (await _promotionRepository
        .PromotionNameExistsAsync(
            dto.PromotionName))
    {
        throw new ConflictException(
            "Tên khuyến mãi đã tồn tại.");
    }

    var promotion =
        _mapper.Map<Promotion>(dto);

    promotion.CreatedAt =
        DateTime.UtcNow;

    promotion.UpdatedAt = null;

    promotion.UsedCount = 0;

    promotion.PromotionRules =
        _mapper.Map<List<PromotionRule>>(
            dto.PromotionRules);

    promotion.PromotionRewards =
        _mapper.Map<List<PromotionReward>>(
            dto.PromotionRewards);

    promotion.PromotionTargets =
        _mapper.Map<List<PromotionTarget>>(
            dto.PromotionTargets);

    await _promotionRepository
        .AddAsync(promotion);

    await _unitOfWork
        .SaveChangesAsync();

    return _mapper.Map<PromotionResponseDto>(
        promotion);
}
    // =====================================================
    // UPDATE
    // =====================================================

  public async Task<PromotionResponseDto>
    UpdatePromotion(
        int id,
        UpdatePromotionDto dto)
{
    ValidateId(id);

    Normalize(dto);

    // Bản tracked (GetPromotionById là AsNoTracking → trước đây sửa không lưu gì)
    var promotion =
        await _promotionRepository
            .GetPromotionForUpdateAsync(id);

    if (promotion == null)
    {
        throw new NotFoundException(
            "Không tìm thấy khuyến mãi.");
    }

    ValidatePromotionInfo(
        dto.UsageLimit,
        dto.Priority,
        dto.IsUnlimitedValidationTime,
        dto.StartedAt,
        dto.EndedAt);

    ValidateTargets(
        dto.PromotionTargets);

    ValidateRules(
        dto.PromotionRules!,
        dto.PromotionTargets,
        dto.LogicalOperator);
    await EnsureRankRulesExistAsync(dto.PromotionRules);

    ValidateRewards(
        dto.PromotionRewards);

    await ResolveGiftVariantsAsync(
        dto.PromotionRewards,
        dto.PromotionTargets);

    if (await _promotionRepository
        .PromotionCodeExistsAsync(
            dto.PromotionCode,
            id))
    {
        throw new ConflictException(
            "Mã khuyến mãi đã tồn tại.");
    }

    if (await _promotionRepository
        .PromotionNameExistsAsync(
            dto.PromotionName,
            id))
    {
        throw new ConflictException(
            "Tên khuyến mãi đã tồn tại.");
    }

    // Lượt đang giữ chỗ (đơn chưa xong) cũng là lượt đã cấp
    if (dto.UsageLimit.HasValue &&
        dto.UsageLimit.Value <
        promotion.UsedCount + promotion.Reserve)
    {
        throw new BadRequestException(
            "Giới hạn lượt dùng không được nhỏ hơn số lượt đã dùng và đang giữ chỗ.");
    }

    // =============================================
    // UPDATE PROMOTION
    // =============================================

    promotion.PromotionCode =
        dto.PromotionCode;

    promotion.PromotionName =
        dto.PromotionName;

    promotion.Description =
        dto.Description;

    promotion.UsageLimit =
        dto.UsageLimit;

    promotion.Priority =
        dto.Priority;

    promotion.IsStackable =
        dto.IsStackable;

    promotion.Channels =
        PromotionChannelRules.Normalize(dto.Channels);

    promotion.IsActive =
        dto.IsActive;

    promotion.StartedAt =
        dto.StartedAt;

    promotion.EndedAt =
        dto.EndedAt;

    promotion.IsUnlimitedValidationTime =
        dto.IsUnlimitedValidationTime;

    promotion.RuleLogicalOperator =
        dto.LogicalOperator;

    // =============================================
    // REPLACE RULES
    // =============================================

    promotion.PromotionRules.Clear();

    foreach (var ruleDto in dto.PromotionRules!)
    {
        var rule =
            _mapper.Map<PromotionRule>(
                ruleDto);

        promotion.PromotionRules.Add(rule);
    }

    // =============================================
    // REPLACE REWARDS
    // =============================================

    promotion.PromotionRewards.Clear();

    foreach (var rewardDto in dto.PromotionRewards)
    {
        var reward =
            _mapper.Map<PromotionReward>(
                rewardDto);

        promotion.PromotionRewards.Add(reward);
    }

    // =============================================
    // REPLACE TARGETS
    // =============================================

    promotion.PromotionTargets.Clear();

    foreach (var targetDto in dto.PromotionTargets)
    {
        var target =
            _mapper.Map<PromotionTarget>(
                targetDto);

        promotion.PromotionTargets.Add(target);
    }

    promotion.UpdatedAt =
        DateTime.UtcNow;

    await _unitOfWork
        .SaveChangesAsync();

    return _mapper.Map<PromotionResponseDto>(
        promotion);
}
    // =====================================================
    // DELETE
    // =====================================================

    public async Task DeletePromotion(int id)
    {
        ValidateId(id);

        // Rule/reward/target là ClientCascade: phải được track thì EF mới xóa kèm (trước đây mọi promotion
        // có target/reward đều bị FK chặn → 409)
        var promotion =
            await _promotionRepository
                .GetPromotionForUpdateAsync(id);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Không tìm thấy khuyến mãi.");
        }

        if (promotion.UsedCount > 0 || promotion.Reserve > 0)
        {
            throw new BadRequestException(
                "Khuyến mãi đã được dùng hoặc đang giữ chỗ cho đơn hàng nên không xóa được, chỉ tắt được.");
        }

        _promotionRepository
            .Delete(promotion);

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Promotion đã có lịch sử sử dụng hoặc đang được dùng, không thể xóa. Hãy vô hiệu hóa promotion.");
    }

    // =====================================================
    // ACTIVATE
    // =====================================================

    public async Task ActivatePromotion(int id)
    {
        ValidateId(id);

        var promotion =
            await _promotionRepository
                .GetByIdAsync(id);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Không tìm thấy khuyến mãi.");
        }

        if (promotion.IsActive)
        {
            throw new BadRequestException(
                "Khuyến mãi đang bật rồi.");
        }

        if (promotion.UsageLimit.HasValue &&
            promotion.UsedCount >=
            promotion.UsageLimit.Value)
        {
            throw new BadRequestException(
                "Khuyến mãi đã hết lượt sử dụng.");
        }

        if (promotion.EndedAt.HasValue &&
            promotion.EndedAt.Value <=
            DateTime.UtcNow)
        {
            throw new BadRequestException(
                "Khuyến mãi đã hết hạn.");
        }

        promotion.IsActive = true;
        promotion.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork
            .SaveChangesAsync();
    }

    // =====================================================
    // DEACTIVATE
    // =====================================================

    public async Task DeactivatePromotion(int id)
    {
        ValidateId(id);

        var promotion =
            await _promotionRepository
                .GetByIdAsync(id);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Không tìm thấy khuyến mãi.");
        }

        if (!promotion.IsActive)
        {
            throw new BadRequestException(
                "Khuyến mãi đang tắt rồi.");
        }

        promotion.IsActive = false;
        promotion.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork
            .SaveChangesAsync();
    }

    // =====================================================
    // ORDERS
    // =====================================================

    public async Task<IEnumerable<OrderResponseDto>>
        GetPromotionOrders(int id)
    {
        await EnsureExists(id);

        var orders =
            await _orderRepository
                .GetOrdersByPromotionId(id);

        return _mapper.Map<List<OrderResponseDto>>(
            orders);
    }

    // =====================================================
    // VOUCHERS
    // =====================================================

    public async Task<IEnumerable<VoucherResponseDto>>
        GetPromotionVouchers(int promotionId)
    {
        await EnsureExists(promotionId);

        var vouchers =
            await _voucherRepository
                .GetVoucherByPromotionIdAsync(promotionId);

        return _mapper.Map<List<VoucherResponseDto>>(
            vouchers);
    }

    // =====================================================
    // COUPONS
    // =====================================================
    public async Task<IEnumerable<CouponResponseDto>>
        GetPromotionCoupons(int promotionId)
    {
        await EnsureExists(promotionId);

        var coupons =
            await _couponRepository
                .GetCouponsByPromotionId(promotionId);

        return _mapper.Map<List<CouponResponseDto>>(
            coupons);
    }

    // =====================================================
    // VALIDATION
    // =====================================================
  
    private static void ValidatePromotionInfo(
        int? usageLimit,
        int priority,
        bool unlimited,
        DateTime startedAt,
        DateTime? endedAt)
    {
        if (usageLimit.HasValue &&
            usageLimit.Value <= 0)
        {
            throw new BadRequestException(
                "Giới hạn lượt dùng phải lớn hơn 0.");
        }

        if (priority < 0)
        {
            throw new BadRequestException(
                "Priority không được nhỏ hơn 0.");
        }

        if (startedAt == default)
        {
            throw new BadRequestException(
                "Thời gian bắt đầu không hợp lệ.");
        }

        if (unlimited)
        {
            if (endedAt.HasValue)
            {
                throw new BadRequestException(
                    "Khuyến mãi không giới hạn thời gian thì không đặt ngày kết thúc.");
            }

            return;
        }

        if (!endedAt.HasValue)
        {
            throw new BadRequestException(
                "Khuyến mãi có thời hạn phải có ngày kết thúc.");
        }

        if (startedAt >= endedAt.Value)
        {
            throw new BadRequestException(
                "Thời gian bắt đầu phải trước thời gian kết thúc.");
        }
    }

   private static void ValidateRules(
    List<CreatePromotionRuleDto> rules,
    List<CreatePromotionTargetDto> targets,
    RuleLogicalOperator? logicalOperator)
{
    // 0 rule → OK
    // 1 rule → OK
    // >= 2 rule → bắt buộc LogicalOperator

    if (rules.Count >= 2 &&
        !logicalOperator.HasValue)
    {
        throw new BadRequestException(
            "Có từ 2 điều kiện trở lên thì phải chọn cách kết hợp (tất cả / một trong).");
    }

    if (rules.Count <= 1 &&
        logicalOperator.HasValue)
    {
        throw new BadRequestException(
            "Chỉ chọn cách kết hợp điều kiện khi có từ 2 điều kiện trở lên.");
    }

    foreach (var rule in rules)
    {
        ValidateRule(rule, targets);
    }
}

// UserRank (s15): giá trị điều kiện = Id hạng admin chọn; engine so theo điểm của hạng → hạng phải tồn tại
private async Task EnsureRankRulesExistAsync(IEnumerable<CreatePromotionRuleDto>? rules)
{
    var rankIds = (rules ?? []).Where(x => x.PromotionRuleType == PromotionRuleType.UserRank).Select(x => (int)x.Value).ToList();
    if (rankIds.Count == 0)
        return;

    var known = await _userRepository.GetRankPointsAsync();
    if (rankIds.Any(id => !known.ContainsKey(id)))
        throw new BadRequestException("Điều kiện hạng thành viên phải chọn một hạng đang có.");
}

// PromotionEngine so sánh giá trị số với 6 toán tử (Compare). Rule engine không đánh giá được thì
// promotion âm thầm không bao giờ áp dụng → từ chối ngay khi tạo/sửa.
private static void ValidateRule(
    CreatePromotionRuleDto rule,
    List<CreatePromotionTargetDto> targets)
{
    if (!Enum.IsDefined(rule.PromotionOperator) ||
        rule.PromotionOperator == PromotionOperator.In)
    {
        throw new BadRequestException(
            $"Toán tử '{rule.PromotionOperator}' không được hỗ trợ cho điều kiện khuyến mãi.");
    }

    if (rule.Value < 0)
    {
        throw new BadRequestException(
            "Giá trị điều kiện khuyến mãi không được nhỏ hơn 0.");
    }

    // Quantity/Amount tính trên sản phẩm của target; không có target thì không bao giờ thỏa
    if (rule.PromotionRuleType is PromotionRuleType.Quantity or PromotionRuleType.Amount &&
        targets.Count == 0)
    {
        throw new BadRequestException(
            "Điều kiện số lượng / tiền của sản phẩm cần ít nhất một đối tượng áp dụng.");
    }

    switch (rule.PromotionRuleType)
    {
        case PromotionRuleType.Quantity:
        case PromotionRuleType.Amount:

        case PromotionRuleType.OrderSubTotal:
        case PromotionRuleType.UserRank:

            break;

        default:
            throw new BadRequestException(
                $"Loại điều kiện {(int)rule.PromotionRuleType} không được hỗ trợ.");
    }
}

   

    // Quà tặng theo GiftMode: phiên bản cố định → variant có thật, ProductId lấy theo variant; "phiên bản nào cũng được"
    // → sản phẩm có thật, không giữ variant; "cùng phiên bản khách mua" → không chọn hàng, cần đối tượng khuyến mãi
    private async Task ResolveGiftVariantsAsync(
        List<CreatePromotionRewardDto> rewards,
        List<CreatePromotionTargetDto>? targets)
    {
        foreach (var reward in rewards.Where(x =>
                     x.PromotionRewardTypes == PromotionRewardTypes.Gifting))
        {
            if (reward.GiftMode == GiftMode.SamePurchasedVariant)
            {
                if ((targets?.Count ?? 0) == 0)
                    throw new BadRequestException("Tặng \"cùng phiên bản khách mua\" cần chọn sản phẩm / danh mục áp dụng.");
                reward.ProductId = null;
                reward.ProductVariantId = null;
                continue;
            }

            if (reward.GiftMode == GiftMode.AnyVariantOfProduct)
            {
                if (await _productVariantRepository.GetByProductIdAsync(reward.ProductId!.Value) is not { Count: > 0 })
                    throw new BadRequestException($"Sản phẩm quà tặng #{reward.ProductId} không có phiên bản nào.");
                reward.ProductVariantId = null;
                continue;
            }

            var variant =
                await _productVariantRepository.GetByIdAsync(reward.ProductVariantId!.Value)
                ?? throw new BadRequestException(
                    $"Không tìm thấy phiên bản quà tặng #{reward.ProductVariantId}.");

            if (reward.ProductId.HasValue && reward.ProductId != variant.ProductID)
            {
                throw new BadRequestException(
                    "Sản phẩm quà tặng không khớp với phiên bản đã chọn.");
            }

            reward.ProductId = variant.ProductID;
        }
    }

    private static void ValidateRewards(
        List<CreatePromotionRewardDto> rewards)
    {
        if (rewards.Count == 0)
        {
            throw new BadRequestException(
                "Khuyến mãi cần ít nhất một phần thưởng.");
        }

        foreach (var reward in rewards)
        {
            ValidateReward(reward);
        }
    }

    private static void ValidateReward(
        CreatePromotionRewardDto reward)
    {
        if (reward.ProductId.HasValue &&
            reward.ProductId <= 0)
        {
            throw new BadRequestException(
                "Sản phẩm không hợp lệ.");
        }

        if (reward.Value.HasValue &&
            reward.Value.Value < 0)
        {
            throw new BadRequestException(
                "Giá trị phần thưởng không được âm.");
        }

        if (reward.MaxDiscountAmount.HasValue &&
            reward.MaxDiscountAmount.Value <= 0)
        {
            throw new BadRequestException(
                "Mức giảm tối đa phải lớn hơn 0.");
        }

        if (reward.Quantity.HasValue &&
            reward.Quantity.Value <= 0)
        {
            throw new BadRequestException(
                "Số lượng quà phải lớn hơn 0.");
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.DiscountPercentage)
        {
            if (!reward.Value.HasValue ||
                reward.Value <= 0 ||
                reward.Value > 100)
            {
                throw new BadRequestException(
                    "Discount percentage phải nằm trong khoảng 0 đến 100.");
            }
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.DiscountFixedPrice)
        {
            if (!reward.Value.HasValue ||
                reward.Value <= 0)
            {
                throw new BadRequestException(
                    "Discount fixed value phải lớn hơn 0.");
            }
        }

        // Giảm phí ship: không có Value thì engine giảm 0 (khuyến mãi âm thầm vô tác dụng)
        if (reward.PromotionRewardTypes is PromotionRewardTypes.DiscountFixedPriceOnShipping
                or PromotionRewardTypes.DiscountPercentageOnShipping)
        {
            if (!reward.Value.HasValue || reward.Value <= 0)
            {
                throw new BadRequestException(
                    "Giảm phí vận chuyển phải có Value lớn hơn 0.");
            }

            if (reward.PromotionRewardTypes == PromotionRewardTypes.DiscountPercentageOnShipping &&
                reward.Value > 100)
            {
                throw new BadRequestException(
                    "Phần trăm giảm phí vận chuyển phải nằm trong khoảng 0 đến 100.");
            }
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.FreeShipping)
        {
            if (reward.Value.HasValue ||
                reward.ProductId.HasValue)
            {
                throw new BadRequestException(
                    "Miễn phí vận chuyển không kèm số tiền, sản phẩm hay số lượng.");
            }
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.Gifting)
        {
            if (!Enum.IsDefined(reward.GiftMode))
                throw new BadRequestException("Kiểu quà tặng không hợp lệ.");

            if (reward.GiftMode == GiftMode.FixedVariant &&
                (!reward.ProductVariantId.HasValue || reward.ProductVariantId <= 0))
            {
                throw new BadRequestException(
                    "Tặng quà cần chọn phiên bản quà tặng.");
            }

            if (reward.GiftMode == GiftMode.AnyVariantOfProduct &&
                (!reward.ProductId.HasValue || reward.ProductId <= 0))
            {
                throw new BadRequestException(
                    "Tặng quà \"phiên bản nào cũng được\" cần chọn sản phẩm quà tặng.");
            }

            if (!reward.Quantity.HasValue ||
                reward.Quantity <= 0)
            {
                throw new BadRequestException(
                    "Tặng quà cần số lượng lớn hơn 0.");
            }
        }
        if(reward.RewardApplicationScope == RewardApplicationScope.Total && reward.PromotionRewardTypes == PromotionRewardTypes.DiscountFixedPrice && reward.MaxDiscountAmount.HasValue)
        {
            throw new BadRequestException("Giảm số tiền trên tổng đã là mức cố định nên không đặt mức giảm tối đa.");
        }
    }

    private static void ValidateTargets(
        List<CreatePromotionTargetDto> targets)
    {
        foreach (var target in targets)
        {
            var count = 0;

            if (target.ProductVariantId.HasValue)
                count++;

            if (target.ProductId.HasValue)
                count++;

            if (target.CategoryId.HasValue)
                count++;

            if (target.TagId.HasValue)
                count++;

            if (count != 1)
            {
                throw new BadRequestException(
                    "Mỗi đối tượng áp dụng chỉ chọn đúng một: phiên bản, sản phẩm, danh mục hoặc tag.");
            }

            if (target.ProductVariantId <= 0 &&
                target.ProductVariantId.HasValue)
            {
                throw new BadRequestException(
                    "Phiên bản không hợp lệ.");
            }

            if (target.ProductId <= 0 &&
                target.ProductId.HasValue)
            {
                throw new BadRequestException(
                    "Sản phẩm không hợp lệ.");
            }

            if (target.CategoryId <= 0 &&
                target.CategoryId.HasValue)
            {
                throw new BadRequestException(
                    "Danh mục không hợp lệ.");
            }

            if (target.TagId <= 0 &&
                target.TagId.HasValue)
            {
                throw new BadRequestException(
                    "Tag không hợp lệ.");
            }
        }
    }
   
    private static void ValidateQuery(
        QueryPromotionDto dto)
    {
        if (dto.CurrentPage < 1)
        {
            throw new BadRequestException(
                "CurrentPage phải >= 1.");
        }

        if (dto.PageSize < 1 ||
            dto.PageSize > 100)
        {
            throw new BadRequestException(
                "PageSize phải từ 1 đến 100.");
        }

        if (!string.IsNullOrWhiteSpace(dto.SortBy) &&
            !AllowedSortFields.Contains(dto.SortBy))
        {
            throw new BadRequestException(
                $"SortBy '{dto.SortBy}' không được hỗ trợ.");
        }
    }

    private static void Normalize(
        CreatePromotionDto dto)
    {
        dto.Channels = PromotionChannelRules.Normalize(dto.Channels);

        // Client gửi "promotionRules": null = không có điều kiện
        dto.PromotionRules ??= [];
        dto.PromotionTargets ??= [];
        dto.PromotionRewards ??= [];

        dto.PromotionCode =
            dto.PromotionCode
                .Trim()
                .ToUpperInvariant();

        dto.PromotionName =
            dto.PromotionName.Trim();

        dto.Description =
            string.IsNullOrWhiteSpace(dto.Description)
                ? null
                : dto.Description.Trim();
    }

    private static void Normalize(
        UpdatePromotionDto dto)
    {
        // Client gửi "promotionRules": null = không có điều kiện
        dto.PromotionRules ??= [];
        dto.PromotionTargets ??= [];
        dto.PromotionRewards ??= [];

        dto.PromotionCode =
            dto.PromotionCode
                .Trim()
                .ToUpperInvariant();

        dto.PromotionName =
            dto.PromotionName.Trim();

        dto.Description =
            string.IsNullOrWhiteSpace(dto.Description)
                ? null
                : dto.Description.Trim();
    }

    private static void ValidateId(int id)
    {
        if (id <= 0)
        {
            throw new BadRequestException(
                "PromotionId không hợp lệ.");
        }
    }

    private async Task EnsureExists(int id)
    {
        ValidateId(id);

        var exists =
            await _promotionRepository
                .GetByIdAsync(id);

        if (exists == null)
        {
            throw new NotFoundException(
                "Không tìm thấy khuyến mãi.");
        }
    }
    private bool IsTargetMatched(
    PromotionTargetData target,
    List<PromotionTargetItem> items)
{
    return target.TargetType switch
    {
        PromotionTargetType.Product =>
            items.Any(x =>
                x.ProductId == target.TargetId),

        PromotionTargetType.ProductVariant =>
            items.Any(x =>
                x.ProductVariantId == target.TargetId),

        PromotionTargetType.Category =>
            items.Any(x =>
                x.CategoryId == target.TargetId),

        PromotionTargetType.Tag =>
            items.Any(x =>
                x.TagIds.Contains(target.TargetId)),

        _ => false
    };
}

    public async Task<List<PromotionTargetItem>> PrepareTargetItems(
    List<PromotionEvaluateItem> items)
{
  

    return items.Select(item =>
    {

        return new PromotionTargetItem
        {
            ProductId = item.ProductId,
            ProductVariantId = item.ProductVariantId,
            CategoryId = item.CategoryId,
            Quantity = item.Quantity,
            TagIds = item.TagIds
        };
    }).ToList();
}
public List<PromotionCandidate> GetUserAppliedPromotionCandidates(
    List<PromotionData> userAppliedPromotions,
    List<PromotionTargetItem> targetItems)
{
    var candidates = new List<PromotionCandidate>();

    foreach (var promotion in userAppliedPromotions)
    {
        // Các target của promotion khớp với ít nhất 1 item
        var matchedTargets = promotion.Targets
            .Where(target =>
                IsTargetMatched(
                    target,
                    targetItems))
            .ToList();

        // Promotion không có target
        // vẫn có thể là candidate vì rule có thể
        // áp dụng ở cấp Order.
        if (promotion.Targets.Count == 0)
        {
            candidates.Add(new PromotionCandidate
            {
                Promotion = promotion,
                MatchedTargets = []
            });

            continue;
        }

        // Promotion có target nhưng không match item nào
        // thì không tạo candidate.
        if (matchedTargets.Count == 0)
            continue;

        candidates.Add(new PromotionCandidate
        {
            Promotion = promotion,
            MatchedTargets = matchedTargets
        });
    }

    return candidates;
}
 public async Task<List<PromotionCandidate>> GetPromotionCandidates(
    List<PromotionTargetItem> items)
{
    var promotions =
        await _promotionRepository
            .GetCandidatePromotions(items, _channel.Channel, _channel.OwnUsage.PromotionIds);

    return promotions
        .Select(promotion =>
        {
            var promotionData =
                MapToPromotionData(promotion);

            var matchedTargets =
                promotionData.Targets
                    .Where(target =>
                        IsTargetMatched(
                            target,
                            items))
                    .ToList();

            return new PromotionCandidate
            {
                Promotion = promotionData,
                MatchedTargets = matchedTargets
            };
        })
        .ToList();
}

private PromotionData MapToPromotionData(
    Promotion promotion)
{
    return new PromotionData
    {
        Id = promotion.Id,

        Name = promotion.PromotionName,

        Priority = promotion.Priority,

        IsStackable = promotion.IsStackable,

        RuleLogicalOperator =
            promotion.RuleLogicalOperator
            ?? RuleLogicalOperator.And,

        Targets = promotion.PromotionTargets
            .Select(target => new PromotionTargetData
            {
                PromotionTargetId = target.Id,

                TargetType = target.TargetType,

                TargetId = target.TargetType switch
                {
                    PromotionTargetType.Product =>
                        target.ProductId!.Value,

                    PromotionTargetType.ProductVariant =>
                        target.ProductVariantId!.Value,

                    PromotionTargetType.Category =>
                        target.CategoryId!.Value,

                    PromotionTargetType.Tag =>
                        target.TagId!.Value,

                    _ => throw new ArgumentOutOfRangeException(
                        nameof(target.TargetType),
                        target.TargetType,
                        "Unsupported promotion target type.")
                }
            })
            .ToList(),

        Rules = promotion.PromotionRules
            .Select(rule => new PromotionRuleData
            {
                Id = rule.Id,

                RuleType = rule.PromotionRuleType,

                Operator = rule.PromotionOperator,

                Value = rule.Value
            })
            .ToList(),

        Rewards = promotion.PromotionRewards
            .Select(reward => new PromotionRewardData
            {
                Id = reward.Id,

                RewardType =
                    reward.PromotionRewardTypes,

                Value =
                    reward.Value ?? 0,

                MaxDiscountValue =
                    reward.MaxDiscountAmount,

                RewardApplicationScope =
                    reward.RewardApplicationScope,

                ShippingPromotion =
                    new ShippingPromotion
                    {
                        IsFreeShipping =
                            reward.PromotionRewardTypes ==
                            PromotionRewardTypes.FreeShipping,

                        ShippingFee = null,

                        CalculatedShippingFee = null,

                        DiscountOnShippingFee =
                            reward.PromotionRewardTypes is
                                PromotionRewardTypes.DiscountFixedPriceOnShipping
                                or PromotionRewardTypes.DiscountPercentageOnShipping
                                    ? reward.Value
                                    : null,

                        MaxDiscountShippingFee =
                            reward.MaxDiscountAmount
                    },

                // Quà: GiftRewardRules.HasGiftSource (phiên bản cố định cần variant, "phiên bản nào cũng được" cần sản phẩm,
                // "cùng phiên bản khách mua" không cần); dữ liệu cũ chỉ có ProductId ở chế độ cố định → bỏ qua như trước
                Gift =
                    reward.PromotionRewardTypes == PromotionRewardTypes.Gifting &&
                    GiftRewardRules.HasGiftSource(reward.GiftMode, reward.ProductId, reward.ProductVariantId)
                        ? new Reward
                        {
                            ProductId =
                                reward.ProductId ?? 0,

                            ProductVariantId =
                                reward.GiftMode == GiftMode.FixedVariant ? reward.ProductVariantId!.Value : 0,

                            Quantity =
                                reward.Quantity ?? 0,

                            Mode = reward.GiftMode,
                            RepeatPerMultiple = reward.GiftRepeatPerMultiple
                        }
                        : null
            })
            .ToList()
    };
}

public List<PromotionCandidate> GetUserAppliedPromotionCandidates(
    List<Promotion> userAppliedPromotions,
    List<PromotionTargetItem> items)
{
    return userAppliedPromotions
        .Select(promotion =>
        {
            var promotionData =
                MapToPromotionData(promotion);

            var matchedTargets =
                promotionData.Targets
                    .Where(target =>
                        IsTargetMatched(
                            target,
                            items))
                    .ToList();

            return new PromotionCandidate
            {
                Promotion = promotionData,

                MatchedTargets = matchedTargets
            };
        })
        .ToList();
}
public async Task<PromotionContext> PreparePromotionContext(
    List<PromotionEvaluateItem> items,
    int userId)
{

    var contextItems = items.Select(item =>
    {

        return new PromotionContextItem
        {
            ProductId = item.ProductId,
            ProductVariantId = item.ProductVariantId,
            CategoryId = item.CategoryId,
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice,
            TagIds = item.TagIds
        };
    }).ToList();

    var userRank =
        await _userRepository.GetUserRankAsync(userId);
    var rankPoints = await _userRepository.GetRankPointsAsync();

    return new PromotionContext
    {
        UserRankPoints = userRank != 0 && rankPoints.TryGetValue(userRank, out var points) ? points : -1,
        RankPointsById = rankPoints,
        Items = contextItems,

        OrderSubtotal = contextItems.Sum(x =>
            x.Quantity * x.UnitPrice),

        UserRank = userRank
    };
}
}