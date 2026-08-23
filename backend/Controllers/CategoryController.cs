using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class CategoryController : ControllerBase
{
    //get /api/category
    //get /api/category/id
    //post /api/category
    //put /api/category/id
    //delete /api/category/id

    private readonly ICategoryService _CategoryService;
    public CategoryController(ICategoryService categoryService)
    {
        _CategoryService = categoryService;
    }


    [HttpGet]
    public async Task<IActionResult> GetCategories()
    {
        var categories = await _CategoryService.GetAllCategories();
        return Ok(categories);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetCategoryById(int id)
    {
        var category = await _CategoryService.GetCategoryById(id);
        return Ok(category);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> CreateNewCategory(CreateCategoryDto createCategoryDto)
    {
        var newCategory = await _CategoryService.CreateCategory(createCategoryDto);
        return Ok(newCategory);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateCategory(int id, UpdateCategoryDto updateCategoryDto)
    {
        var category =await _CategoryService.UpdateCategory(id, updateCategoryDto);
        return Ok(category);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCategoryById(int id)
    {
        await _CategoryService.DeleteCategoryById(id);
        return Ok("xóa category thành công");
    }

}