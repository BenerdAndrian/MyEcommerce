using AutoMapper;
using es;

public class CartProfile : Profile
{
    public CartProfile()
    {
        CreateMap<CartItem, CartItemResponseDto>()
            .ForMember(x => x.CartItemID, opt => opt.MapFrom(x => x.Id))
            // s15v 1d-online: điền bằng ICartCheckoutLines.FillModifiersAsync (cần tên nhóm / lựa chọn)
            .ForMember(x => x.ModifierOptionIds, opt => opt.Ignore())
            .ForMember(x => x.Modifiers, opt => opt.Ignore())
            .ForMember(x => x.ProductID, opt => opt.MapFrom(x => x.ProductVariants.ProductID))
            .ForMember(x => x.ProductName, opt => opt.MapFrom(x => x.ProductVariants.Product.ProductName))
            .ForMember(x => x.Description, opt => opt.MapFrom(x => x.ProductVariants.Product.Description))
            .ForMember(x => x.Price, opt => opt.MapFrom(x => x.ProductVariants.Price))
            .ForMember(x => x.ImageUrl, opt => opt.MapFrom(x =>
                ProductImageRules.PrimaryUrlForVariant(x.ProductVariants)))
            .ForMember(x => x.Options, opt => opt.MapFrom(x =>
                x.ProductVariants.ProductVariantValues
                    .Select(v => new CartItemOptionDto
                    {
                        OptionName = v.OptionValue.ProductOptions.OptionName,
                        OptionValue = v.OptionValue.Value
                    })))
            .ForMember(x => x.Subtotal, opt => opt.MapFrom(x => x.ProductVariants.Price * x.Quantity))
            // s15r: add-on điền bởi CartAddOnService.FillAsync (giá hiện tại qua resolver)
            .ForMember(x => x.AddOns, opt => opt.Ignore())
            .ForMember(x => x.AddOnAmount, opt => opt.Ignore())
            .ForMember(x => x.AddOnWarning, opt => opt.Ignore());
    }
}