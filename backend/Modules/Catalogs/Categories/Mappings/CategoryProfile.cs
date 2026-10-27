using AutoMapper;
using es;

public class CategoryProfile : Profile
{
    public CategoryProfile()
    {
        CreateMap<CreateCategoryDto, Category>()
            // E4: nhóm thuế gán qua api/admin/categories/{id}/tax-category (TaxCategoryService)
            .ForMember(x => x.TaxCategoryId, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.Products, opt => opt.Ignore());
        CreateMap<UpdateCategoryDto, Category>()
            // E4: nhóm thuế gán qua api/admin/categories/{id}/tax-category (TaxCategoryService)
            .ForMember(x => x.TaxCategoryId, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.Products, opt => opt.Ignore());
        // Category chưa có ảnh: ImageUrl để trống
        CreateMap<Category, CategoryResponseDto>()
            .ForMember(x => x.CategoryID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.ImageUrl, opt => opt.Ignore());
    }
}