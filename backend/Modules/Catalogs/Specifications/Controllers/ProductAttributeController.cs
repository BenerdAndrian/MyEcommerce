using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/products/{productId:int}/attributes")]
public class ProductAttributeController : ControllerBase
{
    private readonly IProductAttributeService _service;

    public ProductAttributeController(
        IProductAttributeService service)
    {
        _service = service;
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ProducesResponseType<ProductAttributeResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(
        int productId,
        CreateProductAttributeDto dto)
    {
        var result =
            await _service.CreateAsync(productId, dto);

        return Ok(result);
    }

    [HttpGet]
    [ProducesResponseType<List<ProductAttributeResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        int productId)
    {
        var result =
            await _service.GetByProductIdAsync(productId);

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<ProductAttributeResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(
        int productId,
        int id)
    {
        var result =
            await _service.GetByIdAsync(productId, id);

        return Ok(result);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    [ProducesResponseType<ProductAttributeResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        int productId,
        int id,
        UpdateAttributeValueDto dto)
    {
        return Ok(await _service.UpdateAsync(productId, id, dto));
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(
        int productId,
        int id)
    {
        await _service.DeleteAsync(productId, id);

        return NoContent();
    }
}