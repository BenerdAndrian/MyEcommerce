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
            .ForMember(x => x.DeliveryAddress, opt => opt.MapFrom(x => x.AfterSaleDeliveryAddressSnapshot));

        CreateMap<AfterSalesItem, AfterSaleItemDto>();

        CreateMap<AfterSalesExchangeItem, AfterSaleExchangeItemDto>()
            .ForMember(x => x.ExchangeQuantity, opt => opt.MapFrom(x => x.Quantity));

        // s15t: add-on của món thay thế (cùng hình dạng add-on dòng đơn)
        CreateMap<AfterSaleExchangeAddOn, OrderItemAddOnResponseDto>();

        CreateMap<AfterSaleAddressSnapshot, AfterSaleAddressSnapshotDto>();
    }
}
