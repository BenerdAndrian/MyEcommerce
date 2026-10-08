using AutoMapper;
using es;

public class StockProfile : Profile
{
    public StockProfile()
    {
        CreateMap<Stock, StockResponseDto>();

        CreateMap<CreateStockDto, Stock>();

        CreateMap<UpdateStockDto, Stock>();
    }
}