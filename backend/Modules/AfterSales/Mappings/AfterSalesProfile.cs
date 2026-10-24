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

        // s15t: add-on của món thay thế (cùng hình dạng add-on dòng đơn)
        CreateMap<AfterSaleExchangeAddOn, OrderItemAddOnResponseDto>();

        CreateMap<AfterSaleAddressSnapshot, AfterSaleAddressSnapshotDto>();
    }
}
