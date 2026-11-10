using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api")]
public class ProductVariantController : ControllerBase
{
    private readonly IProductVariantService _productVariantService;

    public ProductVariantController(
        IProductVariantService productVariantService)
    {
        _productVariantService = productVariantService;
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("products/{productId}/variants")]
    [ProducesResponseType<GetProductVariantResponseDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        int productId,
        CreateProductVariantDto dto)
    {
        var result = await _productVariantService.CreateAsync(
            productId,
            dto);
        return CreatedAtAction(
            nameof(GetByProductId),
            new { productId = result.ProductID },
            result);
    }
    
    [HttpGet("products/productVariant/{productId}")]
    [ProducesResponseType<List<GetProductVariantResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByProductId(
        int productId)
    {
        var result = await _productVariantService
            .GetByProductIdAsync(productId);

        return Ok(result);
    }

    [HttpGet("product-variants/{productVariantId}")]
    [ProducesResponseType<GetProductVariantOptionValueResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProductVariantDetailByProductId(int productVariantId)
    {
        var result = await _productVariantService.GetProductVariantDetailByProductId(productVariantId);

        return Ok(result);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPut("product-variants/{id}")]
    [ProducesResponseType<GetProductVariantResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        int id,
        UpdateProductVariantDto dto)
    {
        var result = await _productVariantService.UpdateAsync(
            id,
            dto);

        return Ok(result);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPatch("product-variants/{id:int}/activate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Activate(int id)
    {
        await _productVariantService.SetActiveAsync(id, true);
        return NoContent();
    }

    [Authorize(Roles = "Admin")]
    [HttpPatch("product-variants/{id:int}/deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Deactivate(int id)
    {
        await _productVariantService.SetActiveAsync(id, false);
        return NoContent();
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("product-variants/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await _productVariantService.DeleteAsync(id);

        return NoContent();
    }
}