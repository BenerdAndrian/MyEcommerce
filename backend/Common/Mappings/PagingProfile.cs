using AutoMapper;

// PagedResult<TSource> -> PagedResult<TDest> (cần map item tương ứng)
public class PagingProfile : Profile
{
    public PagingProfile()
    {
        CreateMap(typeof(PagedResult<>), typeof(PagedResult<>));
    }
}
