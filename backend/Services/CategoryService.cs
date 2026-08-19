using AutoMapper;
using es;
using Microsoft.AspNetCore.Http.HttpResults;

public class CategoryService : ICategoryService
{
    private readonly ICategoryRepository _CategoryRepository;
    private readonly IMapper _mapper;
    public CategoryService(ICategoryRepository categoryRepository, IMapper mapper)
    {
        _CategoryRepository = categoryRepository;
        _mapper = mapper;
    }

    public async Task<List<CategoryResponseDto>> GetAllCategories()
    {
        var categories = await _CategoryRepository.GetAllAsync();
        return _mapper.Map<List<CategoryResponseDto>>(categories);
    }

    public async Task<CategoryResponseDto> CreateCategory(CreateCategoryDto createCategoryDto)
    {
        //mapping DTO -> Entity
        // var category = new Category
        // {
        //     CategoryName = createCategoryDto.CategoryName,
        //     CategoryDescription = createCategoryDto.CategoryDescription
        // };
        var category = _mapper.Map<Category>(createCategoryDto);

        var isCategoryExist = await _CategoryRepository.GetByNameAsync(category.CategoryName);
        if (isCategoryExist != null) throw new ConflictException("Category đã tồn tại.");
        await _CategoryRepository.AddAsync(category);

        // return new CategoryResponseDto
        // {
        //     CategoryID = category.CategoryID,
        //     CategoryName = category.CategoryName,
        //     CategoryDescription = category.CategoryDescription
        // };

        return _mapper.Map<CategoryResponseDto>(category);

    }

    public async Task<CategoryResponseDto> GetCategoryById(int id)
    {

        var category = await _CategoryRepository.GetByIDAsync(id);
        if (category == null) throw new NotFoundException("Category không có thật.");

        return _mapper.Map<CategoryResponseDto>(category);

    }

    public async Task<CategoryResponseDto> UpdateCategory(int id, UpdateCategoryDto updateCategoryDto)
    {
        //mapping DTO -> Entity
        var category = _mapper.Map<Category>(updateCategoryDto);
        category.CategoryID = id;
    
        var isCategoryExist = await _CategoryRepository.ExistsAsync(id);
        if (!isCategoryExist) throw new NotFoundException("Category không tồn tại trong db.");
        await _CategoryRepository.UpdateAsync(category);

        return _mapper.Map<CategoryResponseDto>(category);

    }
    public async Task DeleteCategoryById(int id)
    {

        var isCategoryExist = await _CategoryRepository.ExistsAsync(id);
        if (!isCategoryExist) throw new NotFoundException("Category không tồn tại trong db.");
        await _CategoryRepository.DeleteByIdAsync(id);

    }
}