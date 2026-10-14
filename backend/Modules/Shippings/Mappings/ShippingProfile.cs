using AutoMapper;
using es;

public class ShippingProfile : Profile
{
    public ShippingProfile()
    {
        CreateMap<ShipmentProvider, ShipmentProviderResponseDto>()
            .ForMember(x => x.ShipmentProviderId, opt => opt.MapFrom(x => x.Id));

        // ShippingMethod không có phí cơ bản/ngày tối thiểu -> để mặc định
        CreateMap<ShippingMethod, ShippingMethodResponseDto>()
            .ForMember(x => x.ShipmentMethodId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.EstimatedMaxDays, opt => opt.MapFrom(x => x.MaxDeliveryDates ?? 0))
            .ForMember(x => x.BaseFee, opt => opt.Ignore())
            .ForMember(x => x.EstimatedMinDays, opt => opt.Ignore());
    }
}
