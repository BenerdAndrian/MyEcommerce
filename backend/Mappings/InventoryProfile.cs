using AutoMapper;
using es;

public class InventoryProfile : Profile
{
    public InventoryProfile()
    {
        CreateMap<ReceiveInventoryDto, Stock>().ForMember(
            des => des.OnHand,
            opt => opt.MapFrom(src => src.ReceivedProductQuantity)
        );
        CreateMap<Stock,StockResponseDto>();

        CreateMap<ReceiveInventoryDto, StockResponseDto>();

        CreateMap<AdjustInventoryDto, StockResponseDto>();

        CreateMap<ReleaseInventoryDto, StockResponseDto>();

        CreateMap<ReserveInventoryDto, StockResponseDto>();
    }
}