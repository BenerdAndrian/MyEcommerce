using AutoMapper;
using es;

public class AfterSalesProfile : Profile
{
    public AfterSalesProfile()
    {
        CreateMap<AfterSales, AfterSalesDto>()
            .ForMember(x => x.AfterSaleId, opt => opt.MapFrom(x => x.Id));

        CreateMap<AfterSales, AfterSaleDetailDto>()
            .ForMember(x => x.AfterSaleId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.AfterSaleItems, opt => opt.MapFrom(x => x.Item))
            .ForMember(x => x.AfterSaleExchangeItems, opt => opt.MapFrom(x => x.ExchangeItem))
            .ForMember(x => x.PickUpAddress, opt => opt.MapFrom(x => x.AfterSalePickUpAddressSnapshot))
            .ForMember(x => x.DeliveryAddress, opt => opt.MapFrom(x => x.AfterSaleDeliveryAddressSnapshot))
            // Chưa có nguồn dữ liệu cho các trường thanh toán/giao hàng này
            .ForMember(x => x.IsPriceGapPaid, opt => opt.Ignore())
            .ForMember(x => x.IsShipmentPaid, opt => opt.Ignore())
            .ForMember(x => x.DeliveryStatus, opt => opt.Ignore());

        CreateMap<AfterSalesItem, AfterSaleItemDto>();

        CreateMap<AfterSalesExchangeItem, AfterSaleExchangeItemDto>()
            .ForMember(x => x.ExchangeQuantity, opt => opt.MapFrom(x => x.Quantity));

        CreateMap<AfterSaleAddressSnapshot, AfterSaleAddressSnapshotDto>();

        CreateMap<AfterSalesItem, ReturnItem>()
            .ForMember(x => x.OrderId, opt => opt.MapFrom(x => x.AfterSales.OrderId));

        // Dùng để lấy rate trả hàng/giao đổi hàng; Country (CountryCode) chưa map được
        // từ CountryName -> caller phải gán Country (xem docs/modules/aftersales)
        CreateMap<AfterSaleAddressSnapshot, UserAddress>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.UserId, opt => opt.Ignore())
            .ForMember(x => x.IsDefault, opt => opt.Ignore())
            .ForMember(x => x.GeocodedAt, opt => opt.Ignore())
            .ForMember(x => x.GeocodingProvider, opt => opt.Ignore())
            .ForMember(x => x.GeocodingConfidence, opt => opt.Ignore())
            .ForMember(x => x.GeocodingAccuracy, opt => opt.Ignore())
            .ForMember(x => x.GeocodingSource, opt => opt.Ignore())
            .ForMember(x => x.ReceiverPhone, opt => opt.MapFrom(x => x.PhoneNumber))
            .ForMember(x => x.Country, opt => opt.Ignore())
            .ForMember(x => x.CountryId, opt => opt.Ignore())
            .ForMember(x => x.User, opt => opt.Ignore());
    }
}
