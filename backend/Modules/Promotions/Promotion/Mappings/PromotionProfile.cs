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
                dest => dest.PromotionId,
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

        CreateMap<UpdatePromotionDto, Promotion>()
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
                dest => dest.PromotionId,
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

        CreateMap<Promotion, PromotionResponseDto>();

        CreateMap<Promotion, PromotionDetailResponseDto>();

        // =====================================================
        // RULE
        // =====================================================

        CreateMap<CreatePromotionRuleDto, PromotionRule>()
            .ForMember(
                dest => dest.PromotionRuleId,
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
                dest => dest.Category,
                opt => opt.Ignore());

        CreateMap<PromotionRule, PromotionRuleResponseDto>()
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
                        : src.Category.CategoryName));

        // =====================================================
        // REWARD
        // =====================================================

        CreateMap<CreatePromotionRewardDto, PromotionReward>()
            .ForMember(
                dest => dest.PromotionRewardId,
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
                dest => dest.Category,
                opt => opt.Ignore());

        CreateMap<PromotionReward, PromotionRewardResponseDto>()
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
                        : src.Category.CategoryName));

        // =====================================================
        // TARGET
        // =====================================================

        CreateMap<CreatePromotionTargetDto, PromotionTarget>()
            .ForMember(
                dest => dest.PromotionTargetId,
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
                dest => dest.Category,
                opt => opt.Ignore())
            .ForMember(
                dest => dest.Tag,
                opt => opt.Ignore());

        CreateMap<PromotionTarget, PromotionTargetResponseDto>()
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
}