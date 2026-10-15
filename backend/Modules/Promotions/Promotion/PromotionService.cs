using System.Text.Json;
using AutoMapper;
using es;

public class PromotionService : IPromotionService
{
    private readonly IPromotionRepository _promotionRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IUserRepository _userRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IVoucherRepository _voucherRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ITagRepository _tagRepository;
    private readonly IProductTagRepository _ProductTagRepository;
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
        IPromotionRepository promotionRepository,
        IOrderRepository orderRepository,
        IVoucherRepository voucherRepository,
        IPromotionCouponRepository couponRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _userRepository = userRepository;
        _promotionRepository = promotionRepository;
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
                "Không tìm thấy promotion.");
        }

        return _mapper.Map<PromotionDetailResponseDto>(
            promotion);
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
        dto.PromotionRules,
        dto.PromotionTargets,
        dto.LogicalOperator);

    ValidateRewards(
        dto.PromotionRewards);

    await ResolveGiftVariantsAsync(
        dto.PromotionRewards);

    if (await _promotionRepository
        .PromotionCodeExistsAsync(
            dto.PromotionCode))
    {
        throw new BadRequestException(
            "Promotion code đã tồn tại.");
    }

    if (await _promotionRepository
        .PromotionNameExistsAsync(
            dto.PromotionName))
    {
        throw new BadRequestException(
            "Tên Promotion đã tồn tại.");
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

    var promotion =
        await _promotionRepository
            .GetPromotionById(id);

    if (promotion == null)
    {
        throw new NotFoundException(
            "Không tìm thấy promotion.");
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
        dto.PromotionRules,
        dto.PromotionTargets,
        dto.LogicalOperator);

    ValidateRewards(
        dto.PromotionRewards);

    await ResolveGiftVariantsAsync(
        dto.PromotionRewards);

    if (await _promotionRepository
        .PromotionCodeExistsAsync(
            dto.PromotionCode,
            id))
    {
        throw new BadRequestException(
            "Promotion code đã tồn tại.");
    }

    if (await _promotionRepository
        .PromotionNameExistsAsync(
            dto.PromotionName,
            id))
    {
        throw new BadRequestException(
            "Tên Promotion đã tồn tại.");
    }

    if (dto.UsageLimit.HasValue &&
        dto.UsageLimit.Value <
        promotion.UsedCount)
    {
        throw new BadRequestException(
            "UsageLimit không thể nhỏ hơn UsedCount hiện tại.");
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

    foreach (var ruleDto in dto.PromotionRules)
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

        var promotion =
            await _promotionRepository
                .GetByIdAsync(id);

        if (promotion == null)
        {
            throw new NotFoundException(
                "Không tìm thấy promotion.");
        }

        if (promotion.UsedCount > 0)
        {
            throw new BadRequestException(
                "Promotion đã được sử dụng, không thể xóa.");
        }

        await _promotionRepository
            .DeleteByIdAsync(id);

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
                "Không tìm thấy promotion.");
        }

        if (promotion.IsActive)
        {
            throw new BadRequestException(
                "Promotion đang active.");
        }

        if (promotion.UsageLimit.HasValue &&
            promotion.UsedCount >=
            promotion.UsageLimit.Value)
        {
            throw new BadRequestException(
                "Promotion đã hết lượt sử dụng.");
        }

        if (promotion.EndedAt.HasValue &&
            promotion.EndedAt.Value <=
            DateTime.UtcNow)
        {
            throw new BadRequestException(
                "Promotion đã hết hạn.");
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
                "Không tìm thấy promotion.");
        }

        if (!promotion.IsActive)
        {
            throw new BadRequestException(
                "Promotion đã bị vô hiệu.");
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
                "UsageLimit phải lớn hơn 0.");
        }

        if (priority < 0)
        {
            throw new BadRequestException(
                "Priority không được nhỏ hơn 0.");
        }

        if (startedAt == default)
        {
            throw new BadRequestException(
                "StartedAt không hợp lệ.");
        }

        if (unlimited)
        {
            if (endedAt.HasValue)
            {
                throw new BadRequestException(
                    "Promotion không giới hạn thời gian không được có EndedAt.");
            }

            return;
        }

        if (!endedAt.HasValue)
        {
            throw new BadRequestException(
                "Promotion có thời hạn phải có EndedAt.");
        }

        if (startedAt >= endedAt.Value)
        {
            throw new BadRequestException(
                "StartedAt phải nhỏ hơn EndedAt.");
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
            "Promotion có từ 2 rule trở lên phải có LogicalOperator.");
    }

    if (rules.Count <= 1 &&
        logicalOperator.HasValue)
    {
        throw new BadRequestException(
            "LogicalOperator chỉ được sử dụng khi promotion có ít nhất 2 rule.");
    }

    foreach (var rule in rules)
    {
        ValidateRule(rule, targets);
    }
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
            "Điều kiện số lượng/giá trị sản phẩm cần ít nhất một đối tượng áp dụng (target).");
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
                $"PromotionRuleType '{rule.PromotionRuleType}' không được hỗ trợ.");
    }
}



   

    // Quà tặng phải là variant có thật; ProductId luôn lấy theo variant
    private async Task ResolveGiftVariantsAsync(
        List<CreatePromotionRewardDto> rewards)
    {
        foreach (var reward in rewards.Where(x =>
                     x.PromotionRewardTypes == PromotionRewardTypes.Gifting))
        {
            var variant =
                await _productVariantRepository.GetByIdAsync(reward.ProductVariantId!.Value)
                ?? throw new BadRequestException(
                    $"Không tìm thấy variant quà tặng {reward.ProductVariantId}.");

            if (reward.ProductId.HasValue && reward.ProductId != variant.ProductID)
            {
                throw new BadRequestException(
                    "ProductId của quà tặng không khớp với variant.");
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
                "Promotion phải có ít nhất một reward.");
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
                "ProductId không hợp lệ.");
        }

        if (reward.Value.HasValue &&
            reward.Value.Value < 0)
        {
            throw new BadRequestException(
                "Reward Value không được nhỏ hơn 0.");
        }

        if (reward.MaxDiscountAmount.HasValue &&
            reward.MaxDiscountAmount.Value <= 0)
        {
            throw new BadRequestException(
                "MaxDiscountAmount phải lớn hơn 0.");
        }

        if (reward.Quantity.HasValue &&
            reward.Quantity.Value <= 0)
        {
            throw new BadRequestException(
                "ProductQuantity phải lớn hơn 0.");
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

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.FreeShipping)
        {
            if (reward.Value.HasValue ||
                reward.ProductId.HasValue)
            {
                throw new BadRequestException(
                    "FreeShipping không được có Value, ProductId, CategoryId hoặc ProductQuantity.");
            }
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.Gifting)
        {
            if (!reward.ProductVariantId.HasValue ||
                reward.ProductVariantId <= 0)
            {
                throw new BadRequestException(
                    "Gifting phải có ProductVariantId của quà tặng.");
            }

            if (!reward.Quantity.HasValue ||
                reward.Quantity <= 0)
            {
                throw new BadRequestException(
                    "Gifting phải có ProductQuantity lớn hơn 0.");
            }
        }
        if(reward.RewardApplicationScope == RewardApplicationScope.Total && reward.PromotionRewardTypes == PromotionRewardTypes.DiscountFixedPrice && reward.MaxDiscountAmount.HasValue)
        {
            throw new BadRequestException("giảm giá total scope đã có value, không cần MaxDiscount làm gì nữa.");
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
                    "Mỗi PromotionTarget phải có đúng một trong ProductVariantId, ProductId, CategoryId hoặc TagId.");
            }

            if (target.ProductVariantId <= 0 &&
                target.ProductVariantId.HasValue)
            {
                throw new BadRequestException(
                    "ProductVariantId không hợp lệ.");
            }

            if (target.ProductId <= 0 &&
                target.ProductId.HasValue)
            {
                throw new BadRequestException(
                    "ProductId không hợp lệ.");
            }

            if (target.CategoryId <= 0 &&
                target.CategoryId.HasValue)
            {
                throw new BadRequestException(
                    "CategoryId không hợp lệ.");
            }

            if (target.TagId <= 0 &&
                target.TagId.HasValue)
            {
                throw new BadRequestException(
                    "TagId không hợp lệ.");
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
                "Không tìm thấy promotion.");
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
            .GetCandidatePromotions(items);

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

                // Quà tặng cũ chỉ có ProductId (không có variant) không giao được -> bỏ qua
                Gift =
                    reward.ProductId.HasValue && reward.ProductVariantId.HasValue
                        ? new Reward
                        {
                            ProductId =
                                reward.ProductId.Value,

                            ProductVariantId =
                                reward.ProductVariantId.Value,

                            Quantity =
                                reward.Quantity ?? 0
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

    return new PromotionContext
    {
        Items = contextItems,

        OrderSubtotal = contextItems.Sum(x =>
            x.Quantity * x.UnitPrice),

        UserRank = userRank
    };
}

public async Task<List<PromotionChange>>
    CheckoutReconcile(
        List<PromotionReconcileInput> inputs)
{
    if (inputs.Count == 0)
    {
        return [];
    }

    var promotionIds =
        inputs
            .Select(x => x.PromotionId)
            .Distinct()
            .ToList();

    var promotions =
        await _promotionRepository
            .GetForCheckoutReconcileAsync(
                promotionIds);

    var promotionDictionary =
        promotions.ToDictionary(x => x.Id);

    var changes =
        new List<PromotionChange>();

    var now = DateTime.UtcNow;

    foreach (var input in inputs)
    {
        if (!promotionDictionary.TryGetValue(
                input.PromotionId,
                out var promotion))
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.NotFound,

                PromotionId =
                    input.PromotionId,

                Message =
                    "Promotion no longer exists."
            });

            continue;
        }

        // =========================
        // INACTIVE
        // =========================

        if (!promotion.IsActive)
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.Inactive,

                PromotionId =
                    promotion.Id,

                OldValue =
                    "Active",

                NewValue =
                    "Inactive",

                Message =
                    "Promotion is inactive."
            });

            continue;
        }

        // =========================
        // EXPIRED
        // =========================

        if (promotion.EndedAt.HasValue && promotion.EndedAt.Value < now)
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.Expired,

                PromotionId =
                    promotion.Id,

                OldValue =
                    input.EndDate.ToString("O"),

                NewValue =
                    promotion.EndedAt?.ToString("O"),

                Message =
                    "Promotion has expired."
            });

            continue;
        }

        // =========================
        // USAGE LIMIT
        // =========================

        if (promotion.UsageLimit.HasValue &&
            promotion.UsedCount >=
                promotion.UsageLimit.Value)
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.UsageLimitReached,

                PromotionId =
                    promotion.Id,

                OldValue =
                    input.UsedCount.ToString(),

                NewValue =
                    promotion.UsedCount.ToString(),

                Message =
                    "Promotion usage limit has been reached."
            });

            continue;
        }

        // =========================
        // PRIORITY
        // =========================

        if (input.Priority !=
            promotion.Priority)
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.PriorityChanged,

                PromotionId =
                    promotion.Id,

                OldValue =
                    input.Priority.ToString(),

                NewValue =
                    promotion.Priority.ToString(),

                Message =
                    "Promotion priority has changed."
            });
        }

        // =========================
        // STACKABLE
        // =========================

        if (input.IsStackable !=
            promotion.IsStackable)
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.StackableChanged,

                PromotionId =
                    promotion.Id,

                OldValue =
                    input.IsStackable.ToString(),

                NewValue =
                    promotion.IsStackable.ToString(),

                Message =
                    "Promotion stackable setting has changed."
            });
        }

        // =========================
        // RULE
        // =========================

        var currentRules =
            BuildRuleSnapshots(promotion);

        if (!RulesEqual(
                input.Rules,
                currentRules))
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.RuleChanged,

                PromotionId =
                    promotion.Id,

                OldValue =
                    Serialize(input.Rules),

                NewValue =
                    Serialize(currentRules),

                Message =
                    "Promotion rules have changed."
            });
        }

        // =========================
        // REWARD
        // =========================

        var currentRewards =
            BuildRewardSnapshots(promotion);

        if (!RewardsEqual(
                input.Rewards,
                currentRewards))
        {
            changes.Add(new PromotionChange
            {
                Type =
                    PromotionChangeType.RewardChanged,

                PromotionId =
                    promotion.Id,

                OldValue =
                    Serialize(input.Rewards),

                NewValue =
                    Serialize(currentRewards),

                Message =
                    "Promotion rewards have changed."
            });
        }

        // =========================
        // TARGET
        // =========================

        var currentTargets =
            BuildTargetSnapshots(promotion);

        if (!TargetsEqual(
                input.Targets,
                currentTargets))
        {
            changes.AddRange(
                BuildTargetChanges(
                    input.Targets,
                    currentTargets,
                    promotion.Id));
        }
    }

    return changes;
}
private static List<PromotionRuleSnapshot>
    BuildRuleSnapshots(
        Promotion promotion)
{
    return promotion.PromotionRules
        .Select(x => new PromotionRuleSnapshot
        {
            RuleId = x.Id,
            Type = x.PromotionRuleType,
            Operator = x.PromotionOperator.ToString(),
            Value = decimal.TryParse(
                x.Value,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture,
                out var number)
                ? number
                : null,
            StringValue = x.Value
        })
        .ToList();
}
private static List<PromotionRewardSnapshot>
    BuildRewardSnapshots(
        Promotion promotion)
{
    return promotion.PromotionRewards
        .Select(x => new PromotionRewardSnapshot
        {
            RewardId = x.Id,
            Type = x.PromotionRewardTypes,
            Value = x.Value,
            MaxDiscountAmount =
                x.MaxDiscountAmount,
            Scope = x.RewardApplicationScope
        })
        .ToList();
}

private static List<PromotionTargetSnapshot>
    BuildTargetSnapshots(
        Promotion promotion)
{
    return promotion.PromotionTargets
        .Select(x => new PromotionTargetSnapshot
        {
            TargetId = x.Id,

            Type = x.TargetType,

            ProductId =
                x.ProductId,

            ProductVariantId =
                x.ProductVariantId,

            CategoryId =
                x.CategoryId,

            TagId =
                x.TagId
        })
        .ToList();
}
private static string Serialize<T>(
    T value)
{
    return JsonSerializer.Serialize(value);
}
private static bool RulesEqual(
    List<PromotionRuleSnapshot> oldRules,
    List<PromotionRuleSnapshot> newRules)
{
    if (oldRules.Count != newRules.Count)
    {
        return false;
    }

    var oldNormalized =
        oldRules
            .OrderBy(x => x.RuleId)
            .Select(x => new
            {
                x.RuleId,
                x.Type,
                x.Operator,
                x.Value,
                x.StringValue
            })
            .ToList();

    var newNormalized =
        newRules
            .OrderBy(x => x.RuleId)
            .Select(x => new
            {
                x.RuleId,
                x.Type,
                x.Operator,
                x.Value,
                x.StringValue
            })
            .ToList();

    return oldNormalized
        .SequenceEqual(newNormalized);
}
private static bool RewardsEqual(
    List<PromotionRewardSnapshot> oldRewards,
    List<PromotionRewardSnapshot> newRewards)
{
    if (oldRewards.Count != newRewards.Count)
    {
        return false;
    }

    var oldNormalized =
        oldRewards
            .OrderBy(x => x.RewardId)
            .Select(x => new
            {
                x.RewardId,
                x.Type,
                x.Value,
                x.MaxDiscountAmount,
                x.Scope,
                x.GiftProductVariantId
            })
            .ToList();

    var newNormalized =
        newRewards
            .OrderBy(x => x.RewardId)
            .Select(x => new
            {
                x.RewardId,
                x.Type,
                x.Value,
                x.MaxDiscountAmount,
                x.Scope,
                x.GiftProductVariantId
            })
            .ToList();

    return oldNormalized
        .SequenceEqual(newNormalized);
}
private static bool TargetsEqual(
    List<PromotionTargetSnapshot> oldTargets,
    List<PromotionTargetSnapshot> newTargets)
{
    if (oldTargets.Count != newTargets.Count)
    {
        return false;
    }

    var oldNormalized =
        oldTargets
            .OrderBy(x => x.TargetId)
            .Select(x => new
            {
                x.TargetId,
                x.Type,
                x.ProductId,
                x.ProductVariantId,
                x.CategoryId,
                x.TagId
            })
            .ToList();

    var newNormalized =
        newTargets
            .OrderBy(x => x.TargetId)
            .Select(x => new
            {
                x.TargetId,
                x.Type,
                x.ProductId,
                x.ProductVariantId,
                x.CategoryId,
                x.TagId
            })
            .ToList();

    return oldNormalized
        .SequenceEqual(newNormalized);
}
private static List<PromotionChange>
    BuildTargetChanges(
        List<PromotionTargetSnapshot> oldTargets,
        List<PromotionTargetSnapshot> newTargets,
        int promotionId)
{
    var changes =
        new List<PromotionChange>();

    var oldDictionary =
        oldTargets.ToDictionary(x => x.TargetId);

    var newDictionary =
        newTargets.ToDictionary(x => x.TargetId);

    // Target bị xóa
    foreach (var oldTarget in oldTargets)
    {
        if (!newDictionary.ContainsKey(
                oldTarget.TargetId))
        {
            changes.Add(
                CreateTargetChange(
                    promotionId,
                    oldTarget,
                    null,
                    oldTarget));
        }
    }

    // Target được thêm hoặc thay đổi
    foreach (var newTarget in newTargets)
    {
        if (!oldDictionary.TryGetValue(
                newTarget.TargetId,
                out var oldTarget))
        {
            changes.Add(
                CreateTargetChange(
                    promotionId,
                    null,
                    newTarget,
                    newTarget));

            continue;
        }

        if (!TargetEqual(
                oldTarget,
                newTarget))
        {
            changes.Add(
                CreateTargetChange(
                    promotionId,
                    oldTarget,
                    newTarget,
                    newTarget));
        }
    }

    return changes;
}
private static bool TargetEqual(
    PromotionTargetSnapshot oldTarget,
    PromotionTargetSnapshot newTarget)
{
    return
        oldTarget.Type ==
            newTarget.Type &&

        oldTarget.ProductId ==
            newTarget.ProductId &&

        oldTarget.ProductVariantId ==
            newTarget.ProductVariantId &&

        oldTarget.CategoryId ==
            newTarget.CategoryId &&

        oldTarget.TagId ==
            newTarget.TagId;
}

private static PromotionChange
    CreateTargetChange(
        int promotionId,
        PromotionTargetSnapshot? oldTarget,
        PromotionTargetSnapshot? newTarget,
        PromotionTargetSnapshot contextTarget)
{
    return new PromotionChange
    {
        Type =
            PromotionChangeType.TargetChanged,

        PromotionId =
            promotionId,

        ProductId =
            contextTarget.ProductId,

        ProductVariantId =
            contextTarget.ProductVariantId,

        CategoryId =
            contextTarget.CategoryId,

        TagId =
            contextTarget.TagId,

        OldValue =
            oldTarget is null
                ? null
                : Serialize(oldTarget),

        NewValue =
            newTarget is null
                ? null
                : Serialize(newTarget),

        Message =
            "Promotion target has changed."
    };
}
}