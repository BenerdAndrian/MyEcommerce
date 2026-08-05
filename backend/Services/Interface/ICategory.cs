public interface ICategoryService
{
    public Task<List<CategoryResponseDto>> GetAllCategories();

    public Task<CategoryResponseDto> GetCategoryById(int id);
    public Task<CategoryResponseDto> CreateCategory(CreateCategoryDto createCategoryDto);
    public Task<CategoryResponseDto> UpdateCategory(int id, UpdateCategoryDto updateCategoryDto);
    public Task DeleteCategoryById(int id);
}