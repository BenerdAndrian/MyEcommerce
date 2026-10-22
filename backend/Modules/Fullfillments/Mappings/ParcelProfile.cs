
using AutoMapper;

public class ParcelProfile : Profile
{
    public ParcelProfile()
    {
        CreateMap<ParcelItem, ParcelItemDto>()
            .ForMember(x => x.Sku, opt => opt.MapFrom(x => x.ProductVariant != null ? x.ProductVariant.SKU : null))
            .ForMember(x => x.Barcode, opt => opt.MapFrom(x => x.ProductVariant != null ? x.ProductVariant.Barcode : null))
            // P4: cùng luật kẹp với PackingService (kiện bị sửa sau khi quét)
            .ForMember(x => x.ScannedQuantity, opt => opt.MapFrom(x => PackingScanRules.Effective(x)))
            .ForMember(x => x.ProductName, opt => opt.MapFrom(x =>
                x.ProductVariant != null && x.ProductVariant.Product != null
                    ? x.ProductVariant.Product.ProductName
                    : null));
    }
}

