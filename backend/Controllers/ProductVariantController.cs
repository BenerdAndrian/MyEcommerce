using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api")]
public class ProductVariantController : ControllerBase
{
    private readonly IProductVariantService _service;

    public ProductVariantController(
        IProductVariantService service)
    {
        _service = service;
    }

    [HttpPost("products/{productId}/variants")]
    public async Task<IActionResult> Create(
        int productId,
        CreateProductVariantDto dto)
    {
        var result = await _service.CreateAsync(
            productId,
            dto);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.ProductVariantID },
            result);
    }

    [HttpGet("products/{productId}/variants")]
    public async Task<IActionResult> GetByProductId(
        int productId)
    {
        var result = await _service
            .GetByProductIdAsync(productId);

        return Ok(result);
    }

    [HttpGet("product-variants/{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var result = await _service.GetByIdAsync(id);

        return Ok(result);
    }

    [HttpPut("product-variants/{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateProductVariantDto dto)
    {
        var result = await _service.UpdateAsync(
            id,
            dto);

        return Ok(result);
    }

    [HttpDelete("product-variants/{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteAsync(id);

        return NoContent();
    }
}