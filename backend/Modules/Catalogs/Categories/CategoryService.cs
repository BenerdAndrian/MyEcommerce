using AutoMapper;
using es;
using Microsoft.AspNetCore.Http.HttpResults;

public class CategoryService : ICategoryService
{
    private readonly ICategoryRepository _CategoryRepository;
    private readonly IMapper _mapper;
    private readonly IUnitOfWork _unitOfWork;
    public CategoryService(IUnitOfWork unitOfWork,ICategoryRepository categoryRepository, IMapper mapper)
    {
        _unitOfWork = unitOfWork;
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
        var category = _mapper.Map<Category>(createCategoryDto);
        category.CategoryName = category.CategoryName.Trim();
        var isCategoryExist = await _CategoryRepository.GetByNameAsync(category.CategoryName);
        if (isCategoryExist != null) throw new ConflictException("Category đã tồn tại.");
        await _CategoryRepository.AddAsync(category);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CategoryResponseDto>(category);

    }

    public async Task<CategoryResponseDto> GetCategoryById(int id)
    {

        var category = await _CategoryRepository.GetByIdAsync(id);
        if (category == null) throw new NotFoundException("Category không có thật.");

        return _mapper.Map<CategoryResponseDto>(category);

    }

    public async Task<CategoryResponseDto> UpdateCategory(int id, UpdateCategoryDto updateCategoryDto)
    {
        // Sửa trên bản ghi đã lưu: trước s14 map ra entity mới rồi Update → CreatedAt bị ghi đè về mặc định
        var category = await _CategoryRepository.GetByIdAsync(id)
            ?? throw new NotFoundException("Category không tồn tại trong db.");

        // Đổi sang tên của danh mục khác → 409 (trước s15d: không kiểm, tạo 2 danh mục trùng tên)
        var name = updateCategoryDto.CategoryName.Trim();
        var sameName = await _CategoryRepository.GetByNameAsync(name);
        if (sameName != null && sameName.Id != id) throw new ConflictException("Category đã tồn tại.");

        category.CategoryName = name;
        category.CategoryDescription = string.IsNullOrWhiteSpace(updateCategoryDto.CategoryDescription)
            ? null
            : updateCategoryDto.CategoryDescription.Trim();
        category.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<CategoryResponseDto>(category);

    }
    public async Task DeleteCategoryById(int id)
    {

        var isCategoryExist = await _CategoryRepository.ExistsAsync(id);
        if (!isCategoryExist) throw new NotFoundException("Category không tồn tại trong db.");
        await _CategoryRepository.DeleteByIdAsync(id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Danh mục đang có sản phẩm hoặc danh mục con, không thể xóa. Hãy chuyển sản phẩm sang danh mục khác trước.");
    }
}