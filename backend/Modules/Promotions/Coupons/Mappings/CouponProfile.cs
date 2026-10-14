using AutoMapper;
using es;

public class CouponProfile : Profile
{
    public CouponProfile()
    {
        CreateMap<CreateCouponDto, PromotionCoupon>()
            .ForMember(x => x.Description, opt => opt.MapFrom(x => x.Description ?? string.Empty))
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.Promotion, opt => opt.Ignore())
            .ForMember(x => x.UsedCount, opt => opt.Ignore())
            .ForMember(x => x.ReservedCount, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore());

        CreateMap<PromotionCoupon, CouponResponseDto>()
            .ForMember(x => x.PromotionCouponId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.EndedAt, opt => opt.MapFrom(x => x.EndedAt ?? default));

        // Coupon chưa có quan hệ tới user -> Users để trống
        CreateMap<PromotionCoupon, CouponResponseDetailDto>()
            .ForMember(x => x.PromotionCouponId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.EndedAt, opt => opt.MapFrom(x => x.EndedAt ?? default))
            .ForMember(x => x.Users, opt => opt.Ignore());
    }
}
