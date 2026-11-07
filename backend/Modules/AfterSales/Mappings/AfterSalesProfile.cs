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
            .ForMember(x => x.ImageUrls, opt => opt.Ignore());   // nạp riêng ở GetAfterSalesByIdAsync

        CreateMap<AfterSalesItem, AfterSaleItemDto>()
            .ForMember(x => x.ProductName, opt => opt.MapFrom(x => x.ProductVariants != null ? x.ProductVariants.Product.ProductName : null))
            .ForMember(x => x.Sku, opt => opt.MapFrom(x => x.ProductVariants != null ? x.ProductVariants.SKU : null));

        CreateMap<AfterSalesExchangeItem, AfterSaleExchangeItemDto>()
            .ForMember(x => x.ExchangeQuantity, opt => opt.MapFrom(x => x.Quantity))
            .ForMember(x => x.ProductName, opt => opt.MapFrom(x => x.ProductVariant != null ? x.ProductVariant.Product.ProductName : null))
            .ForMember(x => x.Sku, opt => opt.MapFrom(x => x.ProductVariant != null ? x.ProductVariant.SKU : null));

        // s15t: add-on của món thay thế (cùng hình dạng add-on dòng đơn)
        CreateMap<AfterSaleExchangeAddOn, OrderItemAddOnResponseDto>();

        CreateMap<AfterSaleAddressSnapshot, AfterSaleAddressSnapshotDto>();
    }
}
