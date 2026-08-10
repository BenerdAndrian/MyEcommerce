using AutoMapper;
using es;

public class WarehouseProfile : Profile
{
    public WarehouseProfile()
    {
        CreateMap<Warehouse, WarehouseResponseDto>();

        CreateMap<CreateWarehouseDto, Warehouse>();

        CreateMap<UpdateWarehouseDto, Warehouse>();
    }
}