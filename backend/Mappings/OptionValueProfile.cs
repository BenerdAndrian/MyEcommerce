using AutoMapper;
using es;

public class OptionValueProfile : Profile
{
    public OptionValueProfile()
    {
        CreateMap<CreateOptionValueDto, OptionValue>();
        CreateMap<UpdateOptionValueDto, OptionValue>();
        CreateMap<OptionValue, OptionValueResponseDto>();
    }
}