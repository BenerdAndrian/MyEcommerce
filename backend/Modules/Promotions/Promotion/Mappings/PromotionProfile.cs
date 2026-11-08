using System.Globalization;
using AutoMapper;
using es;

public class PromotionProfile : Profile
{
    public PromotionProfile()
    {
        // =====================================================
        // PROMOTION
        // =====================================================

        CreateMap<CreatePromotionDto, Promotion>()
            .ForMember(
                dest => dest.RuleLogicalOperator,
                opt => opt.MapFrom(src => src.LogicalOperator))
            .ForMember(
                dest => dest.Reserve,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionRules,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionRewards,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionTargets,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionCoupons,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionVouchers,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Id,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.CreatedAt,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.UpdatedAt,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.UsedCount,
                opt => opt.Ignore());

        // Kiểu promotion (tự động / áp bằng voucher-coupon) không đổi được khi sửa
        CreateMap<UpdatePromotionDto, Promotion>()
            .ForMember(
                dest => dest.IsUserAppliedPromotion,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.RuleLogicalOperator,
                opt => opt.MapFrom(src => src.LogicalOperator))
            .ForMember(
                dest => dest.Reserve,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionRules,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionRewards,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionTargets,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionCoupons,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionVouchers,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Id,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.CreatedAt,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.UpdatedAt,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.UsedCount,
                opt => opt.Ignore());

        CreateMap<Promotion, PromotionResponseDto>()
            .ForMember(
                dest => dest.PromotionId,
                opt => opt.MapFrom(src => src.Id))
            // Cần truy vấn mã còn dùng được: repository / service điền (PromotionCodeRules.NeedsActiveCode)
            .ForMember(dest => dest.NeedsActiveCode, opt => opt.Ignore());

        CreateMap<Promotion, PromotionDetailResponseDto>()
            .ForMember(
                dest => dest.PromotionId,
                opt => opt.MapFrom(src => src.Id))
            .ForMember(dest => dest.NeedsActiveCode, opt => opt.Ignore())
            .ForMember(
                dest => dest.LogicalOperator,
                opt => opt.MapFrom(src => src.RuleLogicalOperator))
            .ForMember(
                dest => dest.unlimitedTimeDays,
                opt => opt.MapFrom(src => src.IsUnlimitedValidationTime))
            .ForMember(
                dest => dest.VoucherCount,
                opt => opt.MapFrom(src => src.PromotionVouchers.Count))
            .ForMember(
                dest => dest.VoucherUsedCount,
                opt => opt.MapFrom(src => src.PromotionVouchers.Sum(x => x.UsedCount)))
            .ForMember(
                dest => dest.CouponCount,
                opt => opt.MapFrom(src => src.PromotionCoupons.Count))
            .ForMember(
                dest => dest.CouponUsedCount,
                opt => opt.MapFrom(src => src.PromotionCoupons.Sum(x => x.UsedCount)))
            .ForMember(
                dest => dest.Vouchers,
                opt => opt.MapFrom(src => src.PromotionVouchers))
            .ForMember(
                dest => dest.Coupons,
                opt => opt.MapFrom(src => src.PromotionCoupons));

        // =====================================================
        // RULE
        // =====================================================

        CreateMap<CreatePromotionRuleDto, PromotionRule>()
            .ForMember(
                dest => dest.Id,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionId,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Promotion,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Value,
                opt => opt.MapFrom(
                    src => src.Value.ToString(CultureInfo.InvariantCulture)));

        CreateMap<PromotionRule, PromotionRuleResponseDto>()
            .ForMember(
                dest => dest.PromotionRuleId,
                opt => opt.MapFrom(src => src.Id));

        // =====================================================
        // REWARD
        // =====================================================

        CreateMap<CreatePromotionRewardDto, PromotionReward>()
            .ForMember(
                dest => dest.Id,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionId,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Promotion,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Product,
                opt => opt.Ignore());

        CreateMap<PromotionReward, PromotionRewardResponseDto>()
            .ForMember(
                dest => dest.PromotionRewardId,
                opt => opt.MapFrom(src => src.Id))
            .ForMember(
                dest => dest.ProductQuantity,
                opt => opt.MapFrom(src => src.Quantity))
            .ForMember(
                dest => dest.ProductName,
                opt => opt.MapFrom(
                    src => src.Product == null
                        ? null
                        : src.Product.ProductName));

        // =====================================================
        // TARGET
        // =====================================================

        CreateMap<CreatePromotionTargetDto, PromotionTarget>()
            .ForMember(
                dest => dest.Id,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.PromotionId,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Promotion,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Product,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.ProductVariant,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Category,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Tag,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.TargetType,
                opt => opt.MapFrom(src => ResolveTargetType(src)));

        CreateMap<PromotionTarget, PromotionTargetResponseDto>()
            .ForMember(
                dest => dest.PromotionTargetId,
                opt => opt.MapFrom(src => src.Id))
            .ForMember(
                dest => dest.ProductName,
                opt => opt.MapFrom(
                    src => src.Product == null
                        ? null
                        : src.Product.ProductName))
            .ForMember(
                dest => dest.CategoryName,
                opt => opt.MapFrom(
                    src => src.Category == null
                        ? null
                        : src.Category.CategoryName))
            .ForMember(
                dest => dest.TagName,
                opt => opt.MapFrom(
                    src => src.Tag == null
                        ? null
                        : src.Tag.Title));
    }

    // Target cụ thể nhất được ưu tiên: variant > product > category > tag
    private static PromotionTargetType ResolveTargetType(CreatePromotionTargetDto src)
    {
        if (src.ProductVariantId.HasValue)
            return PromotionTargetType.ProductVariant;

        if (src.ProductId.HasValue)
            return PromotionTargetType.Product;

        if (src.CategoryId.HasValue)
            return PromotionTargetType.Category;

        return PromotionTargetType.Tag;
    }
}
