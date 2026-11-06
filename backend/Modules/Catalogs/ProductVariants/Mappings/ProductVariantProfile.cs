using AutoMapper;
using ef;
using es;

public class ProductVariantProfile : Profile
{
    public ProductVariantProfile()
    {
        // Variant mới đang bán; ProductID do service gán; option values tạo riêng
        CreateMap<CreateProductVariantDto, ProductVariants>()
            .ForMember(x => x.IsActive, opt => opt.MapFrom(_ => true))
            // Số đã bán do InventoryService đếm, admin không nhập
            .ForMember(x => x.SoldQuantity, opt => opt.Ignore())
            // SKU do service gán (có thể tự sinh)
            .ForMember(x => x.SKU, opt => opt.Ignore())
            // Mã vạch do service chuẩn hóa + kiểm (BarcodeRules)
            .ForMember(x => x.Barcode, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ProductID, opt => opt.Ignore())
            .ForMember(x => x.Product, opt => opt.Ignore())
            .ForMember(x => x.IsRequiredSeparateParcel, opt => opt.Ignore())
            .ForMember(x => x.PackagingSpec, opt => opt.Ignore())
            .ForMember(x => x.ProductVariantValues, opt => opt.Ignore())
            .ForMember(x => x.ProductImages, opt => opt.Ignore())
            .ForMember(x => x.Stock, opt => opt.Ignore());
        CreateMap<UpdateProductVariantDto, ProductVariants>()
            .ForMember(x => x.Barcode, opt => opt.Ignore())
            .ForMember(x => x.IsActive, opt => opt.Ignore())
            .ForMember(x => x.SoldQuantity, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ProductID, opt => opt.Ignore())
            .ForMember(x => x.Product, opt => opt.Ignore())
            .ForMember(x => x.IsRequiredSeparateParcel, opt => opt.Ignore())
            .ForMember(x => x.PackagingSpec, opt => opt.Ignore())
            .ForMember(x => x.ProductVariantValues, opt => opt.Ignore())
            .ForMember(x => x.ProductImages, opt => opt.Ignore())
            .ForMember(x => x.Stock, opt => opt.Ignore());
        CreateMap<ProductVariants, GetProductVariantResponseDto>()
        .ForMember(x => x.ProductVariantID, opt => opt.MapFrom(x => x.Id))
        .ForMember(
            dest => dest.OptionValues,
            opt => opt.MapFrom(src => src.ProductVariantValues.Select(x =>
               x.OptionValueID
                ).ToList())
        )
        // Còn hàng theo phiên bản: ProductVariantService gán từ IVariantPurchaseAvailability (không có trên entity)
        .ForMember(x => x.OnStock, opt => opt.Ignore())
        .ForMember(x => x.DeliveryAvailable, opt => opt.Ignore())
        .ForMember(x => x.PickupAvailable, opt => opt.Ignore());
    }
}