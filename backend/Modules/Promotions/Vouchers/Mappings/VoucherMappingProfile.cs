using AutoMapper;
using es;

public class VoucherMappingProfile : Profile
{
    public VoucherMappingProfile()
    {
        // =====================================================
        // CREATE
        // =====================================================

        CreateMap<CreateVoucherDto, PromotionVoucher>()
            .ForMember(
                dest => dest.Id,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.Promotion,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.UserVouchers,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.CreatedAt,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.UsedCount,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.ReserveQuantity,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.ClaimedCount,
                opt => opt.Ignore())

            .ForMember(
                dest => dest.UpdatedAt,
                opt => opt.Ignore());

        // =====================================================
        // RESPONSE
        // =====================================================

        CreateMap<PromotionVoucher, VoucherResponseDto>()
            .ForMember(
                dest => dest.PromotionVoucherId,
                opt => opt.MapFrom(
                    src => src.Id))
            .ForMember(
                dest => dest.AssignedCount,
                opt => opt.MapFrom(
                    src => src.UserVouchers.Count));

        // =====================================================
        // DETAIL
        // =====================================================

        CreateMap<PromotionVoucher, VoucherDetailResponseDto>()
            .ForMember(
                dest => dest.PromotionVoucherId,
                opt => opt.MapFrom(
                    src => src.Id))
            .ForMember(
                dest => dest.AssignedCount,
                opt => opt.MapFrom(
                    src => src.UserVouchers.Count))

            .ForMember(
                dest => dest.UsedCount,
                opt => opt.MapFrom(
                    src => src.UsedCount))

            .ForMember(
                dest => dest.Users,
                opt => opt.MapFrom(
                    src => src.UserVouchers));

        // =====================================================
        // USER VOUCHER
        // =====================================================

                CreateMap<UserVoucher, UserVoucherResponseDto>()
            .ForMember(
                dest => dest.UserVoucherId,
                opt => opt.MapFrom(
                    src => src.Id))
            .ForMember(
                dest => dest.Username,
                opt => opt.MapFrom(
                    src => src.User.UserName))

            .ForMember(
                dest => dest.AvatarUrl,
                opt => opt.MapFrom(
                    src => src.User.AvatarUrl));

        // =====================================================
        // USER VOUCHER -> USER DTO
        // =====================================================

        CreateMap<UserVoucher, UserVoucherDto>()
            .ForMember(
                dest => dest.UserId,
                opt => opt.MapFrom(
                    src => src.UserId))

            .ForMember(
                dest => dest.Username,
                opt => opt.MapFrom(
                    src => src.User.UserName))

            .ForMember(
                dest => dest.AvatarUrl,
                opt => opt.MapFrom(
                    src => src.User.AvatarUrl));
    }
}