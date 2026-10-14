using AutoMapper;
using es;

public class InventoryProfile : Profile
{
    public InventoryProfile()
    {
        CreateMap<ReceiveInventoryDto, Stock>().ForMember(
            des => des.OnHand,
            opt => opt.MapFrom(src => src.ReceivedProductQuantity)
        )
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ReservedQuantity, opt => opt.Ignore())
            .ForMember(x => x.ProductVariants, opt => opt.Ignore())
            .ForMember(x => x.Warehouse, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore());
        // Stock -> StockResponseDto nằm ở StockProfile (khai báo 2 lần làm AutoMapper lỗi cấu hình).
        // Các map Receive/Adjust/Release/ReserveInventoryDto -> StockResponseDto đã bỏ:
        // không ai dùng và chỉ cho ra response rỗng.
    }
}