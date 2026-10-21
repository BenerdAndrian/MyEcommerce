using AutoMapper;
using es;

public class OrderProfile : Profile
{
    public OrderProfile()
    {
        // ==========================================
        // Command -> Entity
        // ==========================================

        // CreateOrderCommand/OrderItemCommand -> entity: đã bỏ (OrderService dựng Order trực tiếp)

        


        // ==========================================
        // Order -> OrderResponseDto
        // ==========================================

        CreateMap<Order, OrderResponseDto>()
            .ForMember(x => x.OrderID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.PaymentState, opt => opt.MapFrom(x => x.PaymentStatus))
            // Order có thể giao từ nhiều kho: không còn 1 tên kho cho cả order
            .ForMember(x => x.WarehouseName, opt => opt.Ignore());


        // ==========================================
        // OrderItem -> OrderItemResponseDto
        // ==========================================

              CreateMap<OrderItem, OrderItemResponseDto>()
    .ForMember(
        dest => dest.OrderItemID,
        opt => opt.MapFrom(src => src.Id)
    )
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
    )
    .ForMember(
        dest => dest.ImageUrl,
        opt => opt.MapFrom(src => ProductImageRules.PrimaryUrlForVariant(src.ProductVariants))
    );

        // Chi tiết đơn của khách: thêm phương thức thanh toán + shipment giao hàng (gán ở OrderService)
        CreateMap<Order, OrderDetailDto>()
            .IncludeBase<Order, OrderResponseDto>()
            .ForMember(x => x.Payment, opt => opt.Ignore())
            .ForMember(x => x.Shipments, opt => opt.Ignore());


        // ==========================================
        // ProductVariantValue -> OptionValueResponseDto
        // ==========================================

        CreateMap<ProductVariantValue, OptionValueResponseDto>()
            .ForMember(dest => dest.SortOrder, opt => opt.MapFrom(src => src.OptionValue.SortOrder))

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