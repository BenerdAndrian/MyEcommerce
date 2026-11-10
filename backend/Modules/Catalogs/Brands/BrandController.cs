using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/brands")]
public class BrandController : ControllerBase
{
    private readonly IBrandService _brandService;

    public BrandController(IBrandService brandService)
    {
        _brandService = brandService;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<BrandResponseDto>>> GetAll(
        [FromQuery] QueryBrandDto query)
    {
        var result = await _brandService.GetAllBrands(query);

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BrandResponseDto>> GetById(
        int id)
    {
        var result = await _brandService.GetBrandByIdAsync(id);

        return Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<BrandResponseDto>> Create(
        CreateBrandDto dto)
    {
        var result = await _brandService.CreateBrandAsync(dto);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult<BrandResponseDto>> Update(
        int id,
        UpdateBrandDto dto)
    {
        var result = await _brandService.UpdateBrandAsync(id, dto);

        return Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await _brandService.DeleteBrandAsync(id);

        return NoContent();
    }
}