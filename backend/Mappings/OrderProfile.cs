using AutoMapper;
using es;

public class OrderProfile : Profile
{
    public OrderProfile()
    {
        // ==========================================
        // Command -> Entity
        // ==========================================

        CreateMap<CreateOrderCommand, Order>();

        CreateMap<OrderItemCommand, OrderItem>();


        // ==========================================
        // Order -> OrderResponseDto
        // ==========================================

        CreateMap<Order, OrderResponseDto>();


        // ==========================================
        // OrderItem -> OrderItemResponseDto
        // ==========================================

       CreateMap<OrderItem, OrderItemResponseDto>()
    .ForMember(
        dest => dest.ProductId,
        opt => opt.MapFrom(src => src.ProductVariants.ProductID)
    )
    .ForMember(
        dest => dest.ProductName,
        opt => opt.MapFrom(src => src.ProductVariants.Product.ProductName)
    )
    .ForMember(
        dest => dest.SKU,
        opt => opt.MapFrom(src => src.ProductVariants.SKU)
    )
    .ForMember(
        dest => dest.OptionValues,
        opt => opt.MapFrom(src => src.ProductVariants.ProductVariantValues)
    );


        // ==========================================
        // ProductVariantValue -> OptionValueResponseDto
        // ==========================================

        CreateMap<ProductVariantValue, OptionValueResponseDto>()

            // OptionValueID: lấy trực tiếp từ FK
            .ForMember(
                dest => dest.OptionValueID,
                opt => opt.MapFrom(
                    src => src.OptionValueID
                )
            )

            // ProductOptionID: lấy trực tiếp từ FK
            // của OptionValue
            .ForMember(
                dest => dest.ProductOptionID,
                opt => opt.MapFrom(
                    src => src.OptionValue.ProductOptionID
                )
            )

            // ProductOptionName: lấy từ navigation
            .ForMember(
                dest => dest.ProductOptionName,
                opt => opt.MapFrom(
                    src => src.OptionValue.ProductOptions.OptionName
                )
            )

            // Value: lấy từ OptionValue
            .ForMember(
                dest => dest.Value,
                opt => opt.MapFrom(
                    src => src.OptionValue.Value
                )
            );
    }
}