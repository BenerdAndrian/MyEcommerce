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
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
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

        ValidateRules(
            dto.PromotionRules,
            dto.LogicalOperator);

        ValidateRewards(
            dto.PromotionRewards);

        ValidateTargets(
            dto.PromotionTargets);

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

        ValidateRules(
            dto.PromotionRules,
            dto.LogicalOperator);

        ValidateRewards(
            dto.PromotionRewards);

        ValidateTargets(
            dto.PromotionTargets);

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

        promotion.LogicalOperator =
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
                .GetByIDAsync(id);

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

        await _unitOfWork
            .SaveChangesAsync();
    }

    // =====================================================
    // ACTIVATE
    // =====================================================

    public async Task ActivatePromotion(int id)
    {
        ValidateId(id);

        var promotion =
            await _promotionRepository
                .GetByIDAsync(id);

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
                .GetByIDAsync(id);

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
        GetPromotionVouchers(int id)
    {
        await EnsureExists(id);

        var vouchers =
            await _voucherRepository
                .GetVoucherByPromotionId(id);

        return _mapper.Map<List<VoucherResponseDto>>(
            vouchers);
    }

    // =====================================================
    // COUPONS
    // =====================================================

    public async Task<IEnumerable<CouponResponseDto>>
        GetPromotionCoupons(int id)
    {
        await EnsureExists(id);

        var coupons =
            await _couponRepository
                .GetCouponByPromotionId(id);

        return _mapper.Map<List<CouponResponseDto>>(
            coupons);
    }
    public async Task ValidateRulesOnApplying(int orderId, int promotionId,int userId)
    {
        //Check orderSubtotal
        



        //    OrderSubTotal = 0,
        //check userRank
        //check ProductQuantity
        //check productAmount
        //categoryAmount
        //categoryQuantity
        //product: đối tượng có nằm trong promotion ko?

        //category: đối tượng có nằm trong promotion ko?
  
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
        RuleLogicalOperator? logicalOperator)
    {
        // 0 rule → OK
        // 1 rule → OK
        // >= 2 → bắt buộc operator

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
            ValidateRule(rule);
        }
    }

    private static void ValidateRule(
        CreatePromotionRuleDto rule)
    {
        if (rule.Value < 0)
        {
            throw new BadRequestException(
                "Rule Value không được nhỏ hơn 0.");
        }

        if (rule.ProductId.HasValue &&
            rule.ProductId <= 0)
        {
            throw new BadRequestException(
                "ProductId không hợp lệ.");
        }

        if (rule.CategoryId.HasValue &&
            rule.CategoryId <= 0)
        {
            throw new BadRequestException(
                "CategoryId không hợp lệ.");
        }

        switch (rule.PromotionRuleType)
        {
            case PromotionRuleType.ProductQuantity:
            case PromotionRuleType.ProductAmount:

                if (!rule.ProductId.HasValue)
                {
                    throw new BadRequestException(
                        "Product rule phải có ProductId.");
                }

                if (rule.CategoryId.HasValue)
                {
                    throw new BadRequestException(
                        "Product rule không được có CategoryId.");
                }

                break;

            case PromotionRuleType.CategoryQuantity:
            case PromotionRuleType.CategoryAmount:

                if (!rule.CategoryId.HasValue)
                {
                    throw new BadRequestException(
                        "Category rule phải có CategoryId.");
                }

                if (rule.ProductId.HasValue)
                {
                    throw new BadRequestException(
                        "Category rule không được có ProductId.");
                }

                break;

            case PromotionRuleType.OrderSubTotal:

                if (rule.ProductId.HasValue ||
                    rule.CategoryId.HasValue)
                {
                    throw new BadRequestException(
                        "OrderSubTotal không được có ProductId hoặc CategoryId.");
                }

                break;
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

        if (reward.CategoryId.HasValue &&
            reward.CategoryId <= 0)
        {
            throw new BadRequestException(
                "CategoryId không hợp lệ.");
        }

        if (reward.ProductId.HasValue &&
            reward.CategoryId.HasValue)
        {
            throw new BadRequestException(
                "Reward không thể đồng thời có ProductId và CategoryId.");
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

        if (reward.ProductQuantity.HasValue &&
            reward.ProductQuantity.Value <= 0)
        {
            throw new BadRequestException(
                "ProductQuantity phải lớn hơn 0.");
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.DiscountPercentageOnTotal ||
            reward.PromotionRewardTypes
            == PromotionRewardTypes.discountPercentageOnSingle)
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
            == PromotionRewardTypes.DiscountFixedPriceOnTotal ||
            reward.PromotionRewardTypes
            == PromotionRewardTypes.DiscountFixedPriceOnSingle)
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
                reward.ProductId.HasValue ||
                reward.CategoryId.HasValue ||
                reward.ProductQuantity.HasValue)
            {
                throw new BadRequestException(
                    "FreeShipping không được có Value, ProductId, CategoryId hoặc ProductQuantity.");
            }
        }

        if (reward.PromotionRewardTypes
            == PromotionRewardTypes.Gifting)
        {
            if (!reward.ProductId.HasValue)
            {
                throw new BadRequestException(
                    "Gifting phải có ProductId.");
            }

            if (!reward.ProductQuantity.HasValue ||
                reward.ProductQuantity <= 0)
            {
                throw new BadRequestException(
                    "Gifting phải có ProductQuantity lớn hơn 0.");
            }
        }
    }

    private static void ValidateTargets(
        List<CreatePromotionTargetDto> targets)
    {
        foreach (var target in targets)
        {
            var count = 0;

            if (target.ProductId.HasValue)
                count++;

            if (target.CategoryId.HasValue)
                count++;

            if (target.TagId.HasValue)
                count++;

            if (count != 1)
            {
                throw new BadRequestException(
                    "Mỗi PromotionTarget phải có đúng một trong ProductId, CategoryId hoặc TagId.");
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
                .GetByIDAsync(id);

        if (exists == null)
        {
            throw new NotFoundException(
                "Không tìm thấy promotion.");
        }
    }
    private bool IsTargetMatched(
    PromotionTarget target,
    List<PromotionTargetItem> items)
{
    return target.TargetType switch
    {
        PromotionTargetType.Product =>
            target.ProductId.HasValue &&
            items.Any(x =>
                x.ProductId == target.ProductId.Value),

        PromotionTargetType.ProductVariant =>
            target.ProductVariantId.HasValue &&
            items.Any(x =>
                x.ProductVariantId == target.ProductVariantId.Value),

        PromotionTargetType.Category =>
            target.CategoryId.HasValue &&
            items.Any(x =>
                x.CategoryId == target.CategoryId.Value),

        PromotionTargetType.Tag =>
            target.TagId.HasValue &&
            items.Any(x =>
                x.TagIds.Contains(target.TagId.Value)),

        _ => false
    };
}

    public async Task<List<PromotionTargetItem>> PrepareTargetItems(
    List<OrderItemDto> items)
{
    var variantIds = items
        .Select(x => x.ProductVariantId)
        .Distinct()
        .ToList();

    var variants =
        await _productVariantRepository.GetPromotionDataByVariantIds(
            variantIds);

    return items.Select(item =>
    {
        var variant = variants.First(x =>
            x.ProductVariantId == item.ProductVariantId);

        return new PromotionTargetItem
        {
            ProductId = variant.ProductId,
            ProductVariantId = variant.ProductVariantId,
            CategoryId = variant.CategoryId,
            Quantity = item.Quantity,
            TagIds = variant.TagIds
        };
    }).ToList();
}

 public async Task<List<PromotionCandidate>> GetPromotionCandidates(
    List<PromotionTargetItem> items)
{
    var promotions =
        await _promotionRepository.GetCandidatePromotions(items);

    return promotions
        .Select(promotion => new PromotionCandidate
        {
            Promotion = promotion,

            MatchedTargets = promotion.PromotionTargets
                .Where(target =>
                    IsTargetMatched(target, items))
                .ToList()
        })
        .ToList();
}

public async Task<PromotionContext> PreparePromotionContext(
    List<OrderItemDto> items,
    int userId)
{
    var variantIds = items
        .Select(x => x.ProductVariantId)
        .Distinct()
        .ToList();

    var variants =
        await _productVariantRepository
            .GetPromotionDataByVariantIds(variantIds);

    var contextItems = items.Select(item =>
    {
        var variant = variants.First(x =>
            x.ProductVariantId == item.ProductVariantId);

        return new PromotionContextItem
        {
            ProductId = variant.ProductId,
            ProductVariantId = variant.ProductVariantId,
            CategoryId = variant.CategoryId,
            Quantity = item.Quantity,
            UnitPrice = variant.UnitPrice,
            TagIds = variant.TagIds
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
}