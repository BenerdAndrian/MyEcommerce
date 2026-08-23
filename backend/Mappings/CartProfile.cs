using AutoMapper;
using es;

public class CartProfile : Profile
{
    public CartProfile()
    {
        CreateMap<CartItem, CartItemResponseDto>();
    }
}