using AutoMapper;
using es;

public class StockProfile : Profile
{
    public StockProfile()
    {
        CreateMap<Stock, StockResponseDto>()
            .ForMember(x => x.StockID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.ProductVariantName, opt => opt.MapFrom(x => x.ProductVariants != null ? x.ProductVariants.SKU : string.Empty))
            .ForMember(x => x.WarehouseName, opt => opt.MapFrom(x => x.Warehouse != null ? x.Warehouse.WarehouseName : string.Empty))
            .ForMember(x => x.ProductId, opt => opt.MapFrom(x => x.ProductVariants != null ? x.ProductVariants.ProductID : 0))
            .ForMember(x => x.ProductName, opt => opt.MapFrom(x => x.ProductVariants != null && x.ProductVariants.Product != null ? x.ProductVariants.Product.ProductName : string.Empty))
            .ForMember(x => x.VariantLabel, opt => opt.MapFrom(x => x.ProductVariants != null ? VariantLabelRules.Label(x.ProductVariants) : null))
            // Điền sau bởi InventoryService.WithExpiryAsync (module lô)
            .ForMember(x => x.Expired, opt => opt.Ignore())
            .ForMember(x => x.UsableAvailable, opt => opt.Ignore());

        // DTO "ProductQuantity" = số tồn (OnHand); trước đây không map nên tồn mới luôn = 0
        CreateMap<CreateStockDto, Stock>()
            .ForMember(x => x.OnHand, opt => opt.MapFrom(x => x.ProductQuantity))
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ReservedQuantity, opt => opt.Ignore())
            .ForMember(x => x.ProductVariants, opt => opt.Ignore())
            .ForMember(x => x.Warehouse, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore());

        CreateMap<UpdateStockDto, Stock>()
            .ForMember(x => x.OnHand, opt => opt.MapFrom(x => x.ProductQuantity))
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ReservedQuantity, opt => opt.Ignore())
            .ForMember(x => x.ProductVariants, opt => opt.Ignore())
            .ForMember(x => x.Warehouse, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore());
    }
}