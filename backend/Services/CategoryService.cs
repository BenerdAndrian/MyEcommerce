using es;
using Microsoft.AspNetCore.Http.HttpResults;

public class CategoryService : ICategoryService
{
    private readonly CategoryRepository _CategoryRepository;
    public CategoryService(CategoryRepository categoryRepository)
    {
        _CategoryRepository = categoryRepository;
    }

    public async Task<List<CategoryResponseDto>> GetAllCategories()
    {
        var categories = await _CategoryRepository.GetAllCategories();
        return categories.Select(category => new CategoryResponseDto
        {
            CategoryID = category.CategoryID,
            CategoryName = category.CategoryName,
            CategoryDescription = category.CategoryDescription
        }).ToList();

        
    }

     public async Task<CategoryResponseDto> CreateCategory(CreateCategoryDto createCategoryDto)
    {
        //mapping DTO -> Entity
        var category = new Category
        {
            CategoryName = createCategoryDto.CategoryName,
            CategoryDescription = createCategoryDto.CategoryDescription
        };

        var isCategoryExist = await _CategoryRepository.GetCategoryByName(category.CategoryName);
        if(isCategoryExist != null) throw new ConflictException("Category đã tồn tại.");
        await _CategoryRepository.CreateCategory(category);
        
        return new CategoryResponseDto
        {
            CategoryID = category.CategoryID,
            CategoryName = category.CategoryName,
            CategoryDescription = category.CategoryDescription
        };

    }

     public async Task<CategoryResponseDto> GetCategoryById(int id)
    {

        var category = await _CategoryRepository.GetCategoryById(id);
        if(category == null) throw new NotFoundException("Category không có thật.");
        
        return new CategoryResponseDto
        {
            CategoryID = category.CategoryID,
            CategoryName = category.CategoryName,
            CategoryDescription = category.CategoryDescription
        };

    }

      public async Task<CategoryResponseDto> UpdateCategory(int id, UpdateCategoryDto updateCategoryDto)
    {
        //mapping DTO -> Entity
        var category = new Category
        {
            CategoryID = id,
            CategoryName = updateCategoryDto.CategoryName,
            CategoryDescription = updateCategoryDto.CategoryDescription
        };

        var isCategoryExist = await _CategoryRepository.IsCategoryExist(id);
        if(!isCategoryExist) throw new NotFoundException("Category không tồn tại trong db.");
        await _CategoryRepository.UpdateCategory(category);
        
        return new CategoryResponseDto
        {
            CategoryID = category.CategoryID,
            CategoryName = category.CategoryName,
            CategoryDescription = category.CategoryDescription
        };

    }
  public async Task DeleteCategoryById(int id)
    {

        var isCategoryExist = await _CategoryRepository.IsCategoryExist(id);
        if(!isCategoryExist) throw new NotFoundException("Category không tồn tại trong db.");
        await _CategoryRepository.DeleteCategory(id);

    }
}