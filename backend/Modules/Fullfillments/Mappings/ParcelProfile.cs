
using AutoMapper;

public class ParcelProfile : Profile
{
    public ParcelProfile()
    {
        CreateMap<Parcel, ParcelResponseDto>()
            .ForMember(x => x.ParcelId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.ShipmentId, opt => opt.MapFrom(x => x.OrderWarehouseShipmentId));
        CreateMap<ParcelItem, ParcelItemDto>()
            .ForMember(x => x.Sku, opt => opt.MapFrom(x => x.ProductVariant != null ? x.ProductVariant.SKU : null))
            .ForMember(x => x.Barcode, opt => opt.MapFrom(x => x.ProductVariant != null ? x.ProductVariant.Barcode : null))
            // P4: cùng luật kẹp với PackingService (kiện bị sửa sau khi quét)
            .ForMember(x => x.ScannedQuantity, opt => opt.MapFrom(x => PackingScanRules.Effective(x)))
            .ForMember(x => x.ProductName, opt => opt.MapFrom(x =>
                x.ProductVariant != null && x.ProductVariant.Product != null
                    ? x.ProductVariant.Product.ProductName
                    : null));
        // Shipment, trạng thái, item do service gán
        CreateMap<CreateParcelDto, Parcel>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.OrderWarehouseShipmentId, opt => opt.Ignore())
            .ForMember(x => x.OrderWarehouseShipment, opt => opt.Ignore())
            .ForMember(x => x.ParcelEstimationStatus, opt => opt.Ignore())
            .ForMember(x => x.Message, opt => opt.Ignore())
            .ForMember(x => x.IsOverSized, opt => opt.Ignore())
            .ForMember(x => x.IsManuallyAdjusted, opt => opt.Ignore())
            .ForMember(x => x.Status, opt => opt.Ignore())
            .ForMember(x => x.ParcelItems, opt => opt.Ignore());
    }
}

