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

    ValidateTargets(
        dto.PromotionTargets);

    ValidateRules(
        dto.PromotionRules,
        dto.PromotionTargets,
        dto.LogicalOperator);

    ValidateRewards(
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
        ValidateRule(rule);
    }
}

private static void ValidateRule(
    CreatePromotionRuleDto rule)
{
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
            if (!reward.ProductId.HasValue)
            {
                throw new BadRequestException(
                    "Gifting phải có ProductId.");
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

 public async Task<List<PromotionCandidate>> GetPromotionCandidates(
    List<PromotionTargetItem> items)
{
    var promotions =
        await _promotionRepository
            .GetCandidatePromotions(items);

    return promotions
        .Select(promotion =>
        {
            var promotionData = new PromotionData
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

                                // Chưa gọi shipping provider
                                // nên chưa có shipping fee thực tế.
                                ShippingFee = null,

                                CalculatedShippingFee = null,
                              
                                // Đây chỉ là giá trị cấu hình
                                // của shipping reward, chưa phải
                                // số tiền discount thực tế.
                                DiscountOnShippingFee =
                                    reward.PromotionRewardTypes is
                                        PromotionRewardTypes.DiscountFixedPriceOnShipping
                                        or PromotionRewardTypes.DiscountPercentageOnShipping
                                            ? reward.Value
                                            : null,
                                            
                                MaxDiscountShippingFee = reward.MaxDiscountAmount,
                            },

                        Gift =
                            reward.ProductId.HasValue
                                ? new Reward
                                {
                                    ProductId =
                                        reward.ProductId.Value,

                                    Quantity =
                                        reward.Quantity ?? 0
                                }
                                : null
                    })
                    .ToList()
            };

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

public async Task<List<PromotionChange>> CheckoutReconcile(
    List<PromotionReconcileInput> inputs)
{
    var changes = new List<PromotionChange>();

    if (inputs.Count == 0)
        return changes;

    var promotionIds = inputs
        .Select(x => x.PromotionId)
        .Distinct()
        .ToList();

    var promotions =
        await _promotionRepository
            .GetByIdsAsync(promotionIds);

    var promotionDict = promotions
        .ToDictionary(x => x.Id);

    var now = DateTime.UtcNow;

    foreach (var input in inputs)
    {
        if (!promotionDict.TryGetValue(
                input.PromotionId,
                out var promotion))
        {
            changes.Add(new PromotionChange
            {
                Type = PromotionChangeType.NotFound,
                PromotionId = input.PromotionId
            });

            continue;
        }

        if (!promotion.IsActive)
        {
            changes.Add(new PromotionChange
            {
                Type = PromotionChangeType.Inactive,
                PromotionId = promotion.Id
            });

            continue;
        }

        if (promotion.EndedAt<now)
        {
            changes.Add(new PromotionChange
            {
                Type = PromotionChangeType.Expired,
                PromotionId = promotion.Id
            });

            continue;
        }

        if (promotion.UsageLimit.HasValue &&
            promotion.UsedCount + promotion.Reserve
                >= promotion.UsageLimit.Value)
        {
            changes.Add(new PromotionChange
            {
                Type = PromotionChangeType.UsageLimitReached,
                PromotionId = promotion.Id
            });

            continue;
        }
    }

    return changes;
}
}